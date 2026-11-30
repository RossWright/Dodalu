using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace RossWright.Dodalu.App.Services.Shell;

/// <summary>
/// Publishes recent project folders as Windows taskbar jump-list user tasks.
/// COM jump-list APIs require STA; publish always runs on a dedicated STA thread.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsJumpListRecentProjectsShellList : IRecentProjectsShellList
{
    private const int MaxItems = 8;
    private static readonly Guid DestinationListClsid = new("77F10CF0-3DB5-4966-B520-B7C54FD35ED6");
    private static readonly Guid EnumerableObjectCollectionClsid = new("2D3468C1-36A7-43B6-AC24-D3F02FD9607A");
    private static readonly Guid IidIUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid ObjectArrayIid = new("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9");
    private static readonly PropertyKey TitlePropertyKey = new(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2);

    private readonly object _gate = new();

    public void Publish(IReadOnlyList<string> projectRoots)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // Snapshot for the STA worker (caller may mutate the list later).
        var roots = projectRoots
            .Where(static p => !string.IsNullOrWhiteSpace(p))
            .Take(MaxItems)
            .ToArray();

        Exception? error = null;
        var published = 0;
        string? exe = null;

        var thread = new Thread(() =>
        {
            try
            {
                lock (_gate)
                {
                    exe = ResolveExecutablePath();
                    published = PublishCore(roots, exe);
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        try
        {
            thread.SetApartmentState(ApartmentState.STA);
        }
        catch (ThreadStateException)
        {
            // Ignore — Start will still run; publish may fail and get logged.
        }

        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(5)))
        {
            _ = DodaluLog.ErrorAsync(
                "Timed out publishing Windows jump list",
                new TimeoutException("Jump list STA worker did not finish within 5s."));
            return;
        }

        if (error is not null)
        {
            _ = DodaluLog.ErrorAsync("Failed to publish Windows jump list", error);
            return;
        }

        _ = DodaluLog.InfoAsync(
            "Published Windows jump list",
            new Dictionary<string, string?>
            {
                ["aumid"] = DodaluWindowsShellIds.AppUserModelId,
                ["requested"] = roots.Length.ToString(),
                ["published"] = published.ToString(),
                ["exe"] = exe
            });
    }

    private static int PublishCore(IReadOnlyList<string> projectRoots, string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            throw new InvalidOperationException("Could not resolve Dodalu.exe for jump list tasks.");
        }

        const uint ClsctxInprocServer = 1;
        const uint ClsctxInprocHandler = 2;
        const uint ClsctxInproc = ClsctxInprocServer | ClsctxInprocHandler;

        var clsid = DestinationListClsid;
        var iid = IidIUnknown;
        var hr = CoCreateInstance(ref clsid, null, ClsctxInprocServer, ref iid, out var destObj);
        if (hr < 0)
        {
            Marshal.ThrowExceptionForHR(hr);
        }

        var destinationList = (ICustomDestinationList)destObj!;
        try
        {
            destinationList.SetAppID(DodaluWindowsShellIds.AppUserModelId);
            var removedIid = ObjectArrayIid;
            hr = destinationList.BeginList(out var maxSlots, ref removedIid, out var removedUnknown);
            TryRelease(removedUnknown);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            if (maxSlots == 0)
            {
                destinationList.AbortList();
                return 0;
            }

            clsid = EnumerableObjectCollectionClsid;
            iid = IidIUnknown;
            hr = CoCreateInstance(ref clsid, null, ClsctxInproc, ref iid, out var collectionObj);
            if (hr < 0)
            {
                destinationList.AbortList();
                Marshal.ThrowExceptionForHR(hr);
            }

            var collection = (IObjectCollection)collectionObj!;
            var retained = new List<object>();
            try
            {
                var added = 0;
                foreach (var root in projectRoots)
                {
                    if (added >= MaxItems || !Directory.Exists(root))
                    {
                        continue;
                    }

                    var link = CreateProjectLink(exePath, root);
                    if (link is null)
                    {
                        continue;
                    }

                    retained.Add(link);
                    collection.AddObject(link);
                    added++;
                }

                if (added > 0)
                {
                    // User tasks (not custom categories) — same path PowerShell uses successfully.
                    hr = destinationList.AddUserTasks((IObjectArray)collection);
                    if (hr < 0)
                    {
                        destinationList.AbortList();
                        Marshal.ThrowExceptionForHR(hr);
                    }
                }

                destinationList.CommitList();
                return added;
            }
            finally
            {
                foreach (var link in retained)
                {
                    TryRelease(link);
                }

                Marshal.ReleaseComObject(collection);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(destinationList);
        }
    }

    private static object? CreateProjectLink(string exePath, string projectRoot)
    {
        var fullRoot = Path.GetFullPath(projectRoot);
        var title = Path.GetFileName(fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(title))
        {
            title = fullRoot;
        }

        var link = (IShellLinkW)new CShellLink();
        try
        {
            link.SetPath(exePath);
            link.SetArguments(LaunchArguments.FormatOpenProjectArguments(fullRoot));
            link.SetWorkingDirectory(Path.GetDirectoryName(exePath) ?? fullRoot);
            link.SetDescription(fullRoot);
            var iconPath = Path.Combine(Path.GetDirectoryName(exePath) ?? "", "logo.ico");
            link.SetIconLocation(File.Exists(iconPath) ? iconPath : exePath, 0);
            link.SetShowCmd(0);

            var propertyStore = (IPropertyStore)link;
            using var titleVariant = new PropVariant(title);
            var hr = propertyStore.SetValue(in TitlePropertyKey, titleVariant);
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            hr = propertyStore.Commit();
            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            return link;
        }
        catch (Exception ex)
        {
            _ = DodaluLog.ErrorAsync(
                "Failed to create jump list link",
                ex,
                new Dictionary<string, string?> { ["projectRoot"] = fullRoot });
            Marshal.ReleaseComObject(link);
            return null;
        }
    }

    private static string? ResolveExecutablePath()
    {
        // Prefer the Velopack stub (%LocalAppData%\Dodalu.App\Dodalu.exe) when present so
        // jump-list launches match Start Menu / pinned shortcuts.
        try
        {
            var processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath))
            {
                var currentDir = Path.GetDirectoryName(processPath);
                if (!string.IsNullOrWhiteSpace(currentDir)
                    && string.Equals(Path.GetFileName(currentDir), "current", StringComparison.OrdinalIgnoreCase))
                {
                    var stub = Path.Combine(Path.GetDirectoryName(currentDir)!, "Dodalu.exe");
                    if (File.Exists(stub))
                    {
                        return stub;
                    }
                }

                if (File.Exists(processPath))
                {
                    return processPath;
                }
            }
        }
        catch
        {
            // ignore
        }

        try
        {
            return Process.GetCurrentProcess().MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private static void TryRelease(object? comObject)
    {
        if (comObject is not null)
        {
            Marshal.ReleaseComObject(comObject);
        }
    }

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
    [Guid("6332DEBF-87B5-4670-90C0-5E57B408A49E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICustomDestinationList
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string pszAppID);

        [PreserveSig]
        int BeginList(
            out uint pcMaxSlots,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out object ppvObject);

        [PreserveSig]
        int AppendCategory(
            [MarshalAs(UnmanagedType.LPWStr)] string pszCategory,
            [MarshalAs(UnmanagedType.Interface)] IObjectArray poa);

        void AppendKnownCategory(int category);

        [PreserveSig]
        int AddUserTasks([MarshalAs(UnmanagedType.Interface)] IObjectArray poa);

        void CommitList();

        void GetRemovedDestinations(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppvObject);

        void DeleteList([MarshalAs(UnmanagedType.LPWStr)] string pszAppID);

        void AbortList();
    }

    [ComImport]
    [Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        void GetCount(out uint pcObjects);

        void GetAt(uint uiIndex, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
    }

    [ComImport]
    [Guid("5632B1A4-E38A-400A-928A-D4CD63230295")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectCollection
    {
        void GetCount(out uint pcObjects);

        void GetAt(uint uiIndex, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);

        void AddObject([MarshalAs(UnmanagedType.Interface)] object punk);

        void AddFromArray([MarshalAs(UnmanagedType.Interface)] IObjectArray poaSource);

        void RemoveObject(uint uiIndex);

        void Clear();
    }

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath(
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile,
            int cchMaxPath,
            IntPtr pfd,
            uint fFlags);

        void GetIDList(out IntPtr ppidl);

        void SetIDList(IntPtr pidl);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);

        void GetHotkey(out short pwHotkey);

        void SetHotkey(short wHotkey);

        void GetShowCmd(out uint piShowCmd);

        void SetShowCmd(uint iShowCmd);

        void GetIconLocation(
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath,
            int cchIconPath,
            out int piIcon);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);

        void Resolve(IntPtr hwnd, uint fFlags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint cProps);

        [PreserveSig]
        int GetAt(uint iProp, out PropertyKey pkey);

        [PreserveSig]
        int GetValue([In] in PropertyKey key, [Out] PropVariant pv);

        [PreserveSig]
        int SetValue([In] in PropertyKey key, [In] PropVariant pv);

        [PreserveSig]
        int Commit();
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
