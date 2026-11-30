using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace RossWright.Dodalu.App.Services;

/// <summary>Best-effort global mouse / window-under-cursor (X11 / Win32).</summary>
internal static class ScreenMouse
{
    public static bool TryGetPosition(out PixelPoint point)
    {
        point = default;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return TryGetWindows(out point);
            }

            if (OperatingSystem.IsLinux())
            {
                return TryGetX11(out point);
            }
        }
        catch
        {
            // Ignore.
        }

        return false;
    }

    /// <summary>
    /// True when the cursor is over <paramref name="topLevel"/>'s platform window
    /// (or a child). Uses native hit-testing — not Avalonia PointToClient — so it
    /// stays correct under XWayland where DIP/screen mapping is unreliable.
    /// </summary>
    public static bool IsPointerOverTopLevel(TopLevel topLevel)
    {
        try
        {
            var handle = topLevel.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
            {
                return topLevel.IsPointerOver;
            }

            if (OperatingSystem.IsWindows())
            {
                return TryIsPointerOverWin32(handle);
            }

            if (OperatingSystem.IsLinux())
            {
                return TryIsPointerOverX11(handle);
            }
        }
        catch
        {
            // Fall through.
        }

        return topLevel.IsPointerOver;
    }

    private static bool TryGetWindows(out PixelPoint point)
    {
        point = default;
        if (!GetCursorPos(out var p))
        {
            return false;
        }

        point = new PixelPoint(p.X, p.Y);
        return true;
    }

    private static bool TryIsPointerOverWin32(IntPtr hwnd)
    {
        if (!GetCursorPos(out var p))
        {
            return false;
        }

        var under = WindowFromPoint(p);
        while (under != IntPtr.Zero)
        {
            if (under == hwnd)
            {
                return true;
            }

            under = GetParent(under);
        }

        return false;
    }

    private static bool TryGetX11(out PixelPoint point)
    {
        point = default;
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var root = XDefaultRootWindow(display);
            if (!XQueryPointer(
                    display,
                    root,
                    out _,
                    out _,
                    out var rootX,
                    out var rootY,
                    out _,
                    out _,
                    out _))
            {
                return false;
            }

            point = new PixelPoint(rootX, rootY);
            return true;
        }
        finally
        {
            _ = XCloseDisplay(display);
        }
    }

    private static bool TryIsPointerOverX11(IntPtr ourWindow)
    {
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var root = XDefaultRootWindow(display);
            if (!XQueryPointer(
                    display,
                    root,
                    out _,
                    out _,
                    out var rootX,
                    out var rootY,
                    out _,
                    out _,
                    out _))
            {
                return false;
            }

            if (!XTranslateCoordinates(
                    display,
                    root,
                    ourWindow,
                    rootX,
                    rootY,
                    out var winX,
                    out var winY,
                    out _))
            {
                return false;
            }

            if (!XGetWindowAttributes(display, ourWindow, out var attrs))
            {
                return false;
            }

            return winX >= 0
                && winY >= 0
                && winX < attrs.width
                && winY < attrs.height;
        }
        finally
        {
            _ = XCloseDisplay(display);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XWindowAttributes
    {
        public int x;
        public int y;
        public int width;
        public int height;
        public int border_width;
        public int depth;
        public IntPtr visual;
        public IntPtr root;
        public int class_;
        public int bit_gravity;
        public int win_gravity;
        public int backing_store;
        public ulong backing_planes;
        public ulong backing_pixel;
        public int save_under;
        public IntPtr colormap;
        public int map_installed;
        public int map_state;
        public long all_event_masks;
        public long your_event_mask;
        public long do_not_propagate_mask;
        public int override_redirect;
        public IntPtr screen;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(POINT point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XOpenDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XDefaultRootWindow(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern bool XQueryPointer(
        IntPtr display,
        IntPtr window,
        out IntPtr root,
        out IntPtr child,
        out int rootX,
        out int rootY,
        out int winX,
        out int winY,
        out int mask);

    [DllImport("libX11.so.6")]
    private static extern bool XTranslateCoordinates(
        IntPtr display,
        IntPtr srcWindow,
        IntPtr destWindow,
        int srcX,
        int srcY,
        out int destX,
        out int destY,
        out IntPtr child);

    [DllImport("libX11.so.6")]
    private static extern bool XGetWindowAttributes(
        IntPtr display,
        IntPtr window,
        out XWindowAttributes attributes);
}
