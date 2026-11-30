using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace RossWright.Dodalu.App.Services.Shell;

/// <summary>
/// Ensures the Win32 taskbar button shows the Dodalu logo when an explicit
/// AppUserModelID is set (Velopack <c>velopack.Dodalu.App</c>). Window title-bar
/// icons and Start/Desktop shortcuts can look correct while the running
/// taskbar button still uses a stale/blank AUMID icon association — fix by
/// setting window relaunch icon properties, refreshing ITaskbarList3, and
/// pointing known shortcuts at a side-by-side <c>logo.ico</c>.
/// </summary>
internal static class WindowsTaskbarIcon
{
    private const uint WmSetIcon = 0x0080;
    private static readonly IntPtr IconSmall = 0;
    private static readonly IntPtr IconBig = 1;
    private static readonly IntPtr IconSmall2 = 2;

    private static readonly PropertyKey AppUserModelIdKey = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
    private static readonly PropertyKey RelaunchCommandKey = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 2);
    private static readonly PropertyKey RelaunchDisplayNameKey = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 4);
    private static readonly PropertyKey RelaunchIconResourceKey = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 7);

    [SupportedOSPlatform("windows")]
    public static void ApplyFromProcessExecutable(Window window)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (!TryResolveExePath(out var exePath) || exePath is null)
        {
            return;
        }

        var iconPath = ResolveIconFilePath(exePath) ?? exePath;
        ApplyWindowIcons(hwnd, exePath);
        ApplyRelaunchProperties(hwnd, exePath, iconPath);
        TryFixKnownShortcuts(iconPath);
        RefreshTaskbarButton(hwnd);
    }

    [SupportedOSPlatform("windows")]
    public static void ApplyToMainWindowWhenReady(Window window)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        void Apply() => ApplyFromProcessExecutable(window);

        if (window.IsLoaded)
        {
            Apply();
            // Avalonia RefreshIcon / jump-list publish can run after first layout.
            Dispatcher.UIThread.Post(Apply, DispatcherPriority.Background);
            return;
        }

        EventHandler<RoutedEventArgs>? handler = null;
        handler = (_, _) =>
        {
            window.Loaded -= handler!;
            Dispatcher.UIThread.Post(Apply, DispatcherPriority.Loaded);
            Dispatcher.UIThread.Post(Apply, DispatcherPriority.Background);
        };
        window.Loaded += handler;
    }

    private static void ApplyWindowIcons(IntPtr hwnd, string exePath)
    {
        var large = IntPtr.Zero;
        var small = IntPtr.Zero;
        _ = ExtractIconEx(exePath, 0, out large, out small, 1);
        if (large != IntPtr.Zero)
        {
            _ = SendMessage(hwnd, WmSetIcon, IconBig, large);
        }

        if (small != IntPtr.Zero)
        {
            _ = SendMessage(hwnd, WmSetIcon, IconSmall, small);
            _ = SendMessage(hwnd, WmSetIcon, IconSmall2, small);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void ApplyRelaunchProperties(IntPtr hwnd, string exePath, string iconPath)
    {
        var iid = typeof(IPropertyStore).GUID;
        var hr = SHGetPropertyStoreForWindow(hwnd, ref iid, out var store);
        if (hr < 0 || store is null)
        {
            return;
        }

        try
        {
            // Window-level AUMID + relaunch icon overrides a stale shortcut-icon
            // association for the running taskbar button while keeping grouping.
            SetString(store, AppUserModelIdKey, DodaluWindowsShellIds.AppUserModelId);
            SetString(store, RelaunchCommandKey, Quote(exePath));
            SetString(store, RelaunchDisplayNameKey, "Dodalu");
            SetString(store, RelaunchIconResourceKey, $"{iconPath},0");
            _ = store.Commit();
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    private static void SetString(IPropertyStore store, PropertyKey key, string value)
    {
        using var variant = new PropVariant(value);
        _ = store.SetValue(in key, variant);
    }

    [SupportedOSPlatform("windows")]
    private static void RefreshTaskbarButton(IntPtr hwnd)
    {
        // Same trick Avalonia uses after WM_SETICON: nudge the taskbar to redraw.
        try
        {
            var clsid = new Guid("56FDF344-FD6D-11D0-958A-006097C9A090");
            var iid = typeof(ITaskbarList3).GUID;
            var hr = CoCreateInstance(ref clsid, null, 1, ref iid, out var obj);
            if (hr < 0 || obj is null)
            {
                return;
            }

            var list = (ITaskbarList3)obj;
            try
            {
                list.HrInit();
                list.SetOverlayIcon(hwnd, IntPtr.Zero, null);
            }
            finally
            {
                Marshal.ReleaseComObject(list);
            }
        }
        catch
        {
            // Best-effort shell refresh.
        }
    }

    [SupportedOSPlatform("windows")]
    private static void TryFixKnownShortcuts(string iconPath)
    {
        if (!File.Exists(iconPath))
        {
            return;
        }

        foreach (var shortcut in EnumerateDodaluShortcuts())
        {
            try
            {
                SetShortcutIcon(shortcut, iconPath);
            }
            catch
            {
                // Ignore individual shortcut failures.
            }
        }
    }

    private static List<string> EnumerateDodaluShortcuts()
    {
        var paths = new List<string>
        {
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Programs",
                "Dodalu.lnk"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Dodalu.lnk"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "Dodalu.lnk"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                "Dodalu.lnk"),
        };

        try
        {
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            paths.Add(Path.Combine(userProfile, "OneDrive", "Desktop", "Dodalu.lnk"));
        }
        catch
        {
            // ignore
        }

        return paths
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    [SupportedOSPlatform("windows")]
    private static void SetShortcutIcon(string shortcutPath, string iconPath)
    {
        var link = (IShellLinkW)new CShellLink();
        try
        {
            var file = (IPersistFile)link;
            file.Load(shortcutPath, 0);
            link.SetIconLocation(iconPath, 0);
            file.Save(shortcutPath, true);
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    private static string? ResolveIconFilePath(string exePath)
    {
        var dir = Path.GetDirectoryName(exePath);
        if (string.IsNullOrWhiteSpace(dir))
        {
            return null;
        }

        var beside = Path.Combine(dir, "logo.ico");
        return File.Exists(beside) ? beside : null;
    }

    private static bool TryResolveExePath(out string? exePath)
    {
        exePath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            return true;
        }

        try
        {
            exePath = Process.GetCurrentProcess().MainModule?.FileName;
        }
        catch
        {
            exePath = null;
        }

        return !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath);
    }

    private static string Quote(string path) =>
        path.Contains(' ', StringComparison.Ordinal) ? $"\"{path}\"" : path;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(
        string lpszFile,
        int nIconIndex,
        out IntPtr phiconLarge,
        out IntPtr phiconSmall,
        uint nIcons);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(
        IntPtr hwnd,
        ref Guid riid,
        out IPropertyStore ppv);

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(
        ref Guid clsid,
        [MarshalAs(UnmanagedType.IUnknown)] object? inner,
        uint context,
        ref Guid iid,
        [MarshalAs(UnmanagedType.IUnknown)] out object? result);

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    [ClassInterface(ClassInterfaceType.None)]
    private class CShellLink;

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath(
            [Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile,
            int cchMaxPath,
            IntPtr pfd,
            uint fFlags);

        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out uint piShowCmd);
        void SetShowCmd(uint iShowCmd);
        void GetIconLocation(
            [Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath,
            int cchIconPath,
            out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PropertyKey pkey);
        [PreserveSig] int GetValue([In] in PropertyKey key, [Out] PropVariant pv);
        [PreserveSig] int SetValue([In] in PropertyKey key, [In] PropVariant pv);
        [PreserveSig] int Commit();
    }

    [ComImport]
    [Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fFullscreen);
        void SetProgressValue(IntPtr hwnd, ulong ullCompleted, ulong ullTotal);
        void SetProgressState(IntPtr hwnd, int tbpFlags);
        void RegisterTab(IntPtr hwndTab, IntPtr hwndMDI);
        void UnregisterTab(IntPtr hwndTab);
        void SetTabOrder(IntPtr hwndTab, IntPtr hwndInsertBefore);
        void SetTabActive(IntPtr hwndTab, IntPtr hwndMDI, uint dwReserved);
        [PreserveSig]
        int ThumbBarAddButtons(IntPtr hwnd, uint cButtons, IntPtr pButtons);
        [PreserveSig]
        int ThumbBarUpdateButtons(IntPtr hwnd, uint cButtons, IntPtr pButtons);
        void ThumbBarSetImageList(IntPtr hwnd, IntPtr himl);
        void SetOverlayIcon(
            IntPtr hwnd,
            IntPtr hIcon,
            [MarshalAs(UnmanagedType.LPWStr)] string? pszDescription);
        void SetThumbnailTooltip(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string? pszTip);
        void SetThumbnailClip(IntPtr hwnd, IntPtr prcClip);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private readonly struct PropertyKey
    {
        private readonly Guid _fmtid;
        private readonly uint _pid;

        public PropertyKey(Guid fmtid, uint pid)
        {
            _fmtid = fmtid;
            _pid = pid;
        }
    }

    [StructLayout(LayoutKind.Explicit)]
    private sealed class PropVariant : IDisposable
    {
        [FieldOffset(0)] private readonly ushort _vt;
        [FieldOffset(8)] private readonly IntPtr _ptr;

        public PropVariant(string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            _vt = (ushort)VarEnum.VT_LPWSTR;
            _ptr = Marshal.StringToCoTaskMemUni(value);
        }

        public void Dispose()
        {
            PropVariantClear(this);
            GC.SuppressFinalize(this);
        }

        ~PropVariant() => PropVariantClear(this);

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear([In, Out] PropVariant pvar);
    }
}
