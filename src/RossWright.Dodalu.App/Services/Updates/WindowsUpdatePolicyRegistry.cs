using System.Runtime.Versioning;
using Microsoft.Win32;

namespace RossWright.Dodalu.App.Services.Updates;

internal static class WindowsUpdatePolicyRegistry
{
    public static IReadOnlyList<int?> ReadDisableUpdateChecksFlags()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        return ReadWindowsFlags();
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<int?> ReadWindowsFlags() =>
    [
        Read(RegistryHive.LocalMachine, UpdateChecksPolicy.PoliciesKeyPath),
        Read(RegistryHive.CurrentUser, UpdateChecksPolicy.PoliciesKeyPath),
        Read(RegistryHive.LocalMachine, UpdateChecksPolicy.RegistryKeyPath),
        Read(RegistryHive.CurrentUser, UpdateChecksPolicy.RegistryKeyPath)
    ];

    [SupportedOSPlatform("windows")]
    private static int? Read(RegistryHive hive, string subKey)
    {
        try
        {
            using var key = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64)
                .OpenSubKey(subKey);
            var raw = key?.GetValue(UpdateChecksPolicy.DisableUpdateChecksValueName);
            return CoerceDword(raw);
        }
        catch
        {
            return null;
        }
    }

    internal static int? CoerceDword(object? raw)
    {
        return raw switch
        {
            int n => n,
            long n => n > int.MaxValue ? int.MaxValue : (int)n,
            string s when int.TryParse(s, out var n) => n,
            _ => null
        };
    }
}
