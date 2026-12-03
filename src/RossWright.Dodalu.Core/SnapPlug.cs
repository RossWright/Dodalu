using System.Diagnostics;

namespace RossWright.Dodalu.Core;

/// <summary>
/// <c>snapctl is-connected &lt;plug&gt;</c> from inside a snap.
/// A missing snapctl, a timeout, or a non-zero exit means the plug is not connected.
/// </summary>
public static class SnapPlug
{
    public static bool IsConnected(string plugName)
    {
        if (string.IsNullOrWhiteSpace(plugName))
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "snapctl",
                ArgumentList = { "is-connected", plugName.Trim() },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            if (process is null)
            {
                return false;
            }

            if (!process.WaitForExit(3000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                    // The probe is best-effort.
                }

                return false;
            }

            return process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
