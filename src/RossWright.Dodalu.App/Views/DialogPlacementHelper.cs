using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Views;

public static class DialogPlacementHelper
{
    /// <summary>Minimum gap between a near-launcher dialog and the owner window edge (DIP).</summary>
    public const double EdgeMarginDip = 50;

    public static async Task<T> ShowAsync<T>(
        Window dialog,
        Window owner,
        DialogPlacementMode placement,
        Control? launcher = null,
        PixelRect? launcherScreenBounds = null)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(owner);

        var bounds = launcherScreenBounds ?? CaptureLauncherBounds(launcher);
        if (placement == DialogPlacementMode.NearLauncher && bounds is not null)
        {
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            var anchor = bounds.Value;
            void OnOpened(object? sender, EventArgs e)
            {
                dialog.Opened -= OnOpened;
                PositionNearLauncher(dialog, owner, anchor);
            }

            dialog.Opened += OnOpened;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        return await dialog.ShowDialog<T>(owner);
    }

    public static PixelRect? CaptureLauncherBounds(Control? launcher)
    {
        if (launcher is null)
        {
            return null;
        }

        try
        {
            var topLeft = launcher.PointToScreen(new Point(0, 0));
            var bottomRight = launcher.PointToScreen(new Point(launcher.Bounds.Width, launcher.Bounds.Height));
            var x = Math.Min(topLeft.X, bottomRight.X);
            var y = Math.Min(topLeft.Y, bottomRight.Y);
            var width = Math.Abs(bottomRight.X - topLeft.X);
            var height = Math.Abs(bottomRight.Y - topLeft.Y);
            if (width < 1 || height < 1)
            {
                return null;
            }

            return new PixelRect(x, y, width, height);
        }
        catch
        {
            return null;
        }
    }

    public static void PositionNearLauncher(Window dialog, Window owner, Control launcher)
    {
        var bounds = CaptureLauncherBounds(launcher);
        if (bounds is null)
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            return;
        }

        PositionNearLauncher(dialog, owner, bounds.Value);
    }

    public static void PositionNearLauncher(Window dialog, Window owner, PixelRect launcherBounds)
    {
        try
        {
            var scaling = owner.RenderScaling <= 0 ? 1.0 : owner.RenderScaling;
            var dialogWidth = dialog.Bounds.Width > 1
                ? dialog.Bounds.Width
                : dialog.Width > 0 ? dialog.Width : 420;
            var dialogHeight = dialog.Bounds.Height > 1
                ? dialog.Bounds.Height
                : dialog.Height > 0 ? dialog.Height : 360;

            var pixelWidth = dialogWidth * scaling;
            var pixelHeight = dialogHeight * scaling;
            var marginPx = (int)Math.Round(EdgeMarginDip * scaling);
            var gapPx = 8 * scaling;

            var clampArea = ResolveClampArea(owner);
            var position = ComputeNearLauncherPosition(
                launcherBounds,
                pixelWidth,
                pixelHeight,
                clampArea,
                marginPx,
                gapPx);

            dialog.Position = position;
        }
        catch
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
    }

    /// <summary>
    /// Places the dialog under the launcher, then clamps it inside <paramref name="clampArea"/>
    /// with at least <paramref name="marginPx"/> on each side when space allows.
    /// </summary>
    internal static PixelPoint ComputeNearLauncherPosition(
        PixelRect launcherBounds,
        double dialogPixelWidth,
        double dialogPixelHeight,
        PixelRect clampArea,
        int marginPx,
        double gapBelowLauncherPx)
    {
        var launcherCenterX = launcherBounds.X + (launcherBounds.Width / 2.0);
        var launcherBottom = launcherBounds.Y + launcherBounds.Height;

        var x = (int)Math.Round(launcherCenterX - (dialogPixelWidth / 2));
        var y = (int)Math.Round(launcherBottom + gapBelowLauncherPx);

        var width = (int)Math.Ceiling(dialogPixelWidth);
        var height = (int)Math.Ceiling(dialogPixelHeight);
        marginPx = Math.Max(0, marginPx);

        return new PixelPoint(
            ClampAxis(x, width, clampArea.X, clampArea.Width, marginPx),
            ClampAxis(y, height, clampArea.Y, clampArea.Height, marginPx));
    }

    private static int ClampAxis(int origin, int size, int areaOrigin, int areaLength, int margin)
    {
        if (areaLength <= 0)
        {
            return origin;
        }

        var min = areaOrigin + margin;
        var max = areaOrigin + areaLength - size - margin;
        if (max >= min)
        {
            return Math.Clamp(origin, min, max);
        }

        // Dialog (plus margins) does not fit — keep it inside the area as well as possible.
        var tightMin = areaOrigin;
        var tightMax = areaOrigin + areaLength - size;
        if (tightMax >= tightMin)
        {
            return Math.Clamp(origin, tightMin, tightMax);
        }

        return areaOrigin;
    }

    private static PixelRect ResolveClampArea(Window owner)
    {
        var ownerArea = CaptureOwnerBounds(owner);
        var screen = owner.Screens?.ScreenFromWindow(owner)
            ?? owner.Screens?.Primary;
        var screenArea = screen?.WorkingArea;

        if (ownerArea is null && screenArea is null)
        {
            return new PixelRect(0, 0, int.MaxValue / 4, int.MaxValue / 4);
        }

        if (ownerArea is null)
        {
            return screenArea!.Value;
        }

        if (screenArea is null)
        {
            return ownerArea.Value;
        }

        return Intersect(ownerArea.Value, screenArea.Value);
    }

    private static PixelRect? CaptureOwnerBounds(Window owner)
    {
        try
        {
            if (owner.Bounds.Width < 1 || owner.Bounds.Height < 1)
            {
                return null;
            }

            var topLeft = owner.PointToScreen(new Point(0, 0));
            var bottomRight = owner.PointToScreen(new Point(owner.Bounds.Width, owner.Bounds.Height));
            var x = Math.Min(topLeft.X, bottomRight.X);
            var y = Math.Min(topLeft.Y, bottomRight.Y);
            var width = Math.Abs(bottomRight.X - topLeft.X);
            var height = Math.Abs(bottomRight.Y - topLeft.Y);
            if (width < 1 || height < 1)
            {
                return null;
            }

            return new PixelRect(x, y, width, height);
        }
        catch
        {
            return null;
        }
    }

    private static PixelRect Intersect(PixelRect a, PixelRect b)
    {
        var x = Math.Max(a.X, b.X);
        var y = Math.Max(a.Y, b.Y);
        var right = Math.Min(a.X + a.Width, b.X + b.Width);
        var bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
        var width = Math.Max(0, right - x);
        var height = Math.Max(0, bottom - y);
        return new PixelRect(x, y, width, height);
    }
}
