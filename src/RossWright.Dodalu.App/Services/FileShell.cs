using System.Diagnostics;

namespace RossWright.Dodalu.App.Services;

/// <summary>Opens a file with the OS registered application.</summary>
public static class FileShell
{
    public static bool TryOpen(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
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
