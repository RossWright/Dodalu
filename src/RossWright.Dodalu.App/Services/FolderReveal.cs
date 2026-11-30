using System.Diagnostics;

namespace RossWright.Dodalu.App.Services;

/// <summary>Opens a project folder in the OS file manager.</summary>
public static class FolderReveal
{
    public static bool TryOpen(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
