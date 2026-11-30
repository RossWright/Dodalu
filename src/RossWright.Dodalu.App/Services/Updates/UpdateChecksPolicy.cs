namespace RossWright.Dodalu.App.Services.Updates;

/// <summary>
/// IT kill switch for update-feed phone-home. Separate from
/// <see cref="SelfUpdateCapability"/> (whether this install can apply a
/// Velopack update). MSI still checks unless this policy is on.
/// </summary>
public static class UpdateChecksPolicy
{
    /// <summary>
    /// Marker next to <c>Dodalu.exe</c>. MSI writes this when
    /// <c>DISABLEUPDATES=1</c>.
    /// </summary>
    public const string NoPhoneHomeSidecarFileName = "dodalu-no-phone-home";

    public const string RegistryKeyPath = @"Software\Pross Co\Dodalu";

    public const string PoliciesKeyPath = @"Software\Policies\Pross Co\Dodalu";

    public const string DisableUpdateChecksValueName = "DisableUpdateChecks";

    public const string MsiDisableUpdatesProperty = "DISABLEUPDATES";

    public static bool HasNoPhoneHomeSidecar(string? baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            return false;
        }

        return File.Exists(Path.Combine(baseDirectory, NoPhoneHomeSidecarFileName));
    }

    /// <summary>
    /// False when the sidecar exists or any policy DWORD is greater than zero.
    /// Pass <paramref name="policyValues"/> in tests; otherwise the Windows
    /// registry is read (no-op on other OS).
    /// </summary>
    public static bool AreAllowed(string? baseDirectory, IEnumerable<int?>? policyValues = null)
    {
        if (HasNoPhoneHomeSidecar(baseDirectory))
        {
            return false;
        }

        var values = policyValues ?? WindowsUpdatePolicyRegistry.ReadDisableUpdateChecksFlags();
        foreach (var value in values)
        {
            if (value is > 0)
            {
                return false;
            }
        }

        return true;
    }
}
