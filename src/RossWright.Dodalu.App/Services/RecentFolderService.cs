using RossWright.Dodalu.App.Models;

namespace RossWright.Dodalu.App.Services;

public sealed class RecentFolderService
{
    private readonly string _settingsPath;

    public RecentFolderService(string? settingsPath = null)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        _settingsPath = settingsPath ?? Path.Combine(appData, "Dodalu", "settings.json");
    }

    public async Task<AppSettings> LoadAsync()
    {
        if (!File.Exists(_settingsPath))
        {
            return new AppSettings();
        }

        try
        {
            return await JsonFile.ReadAsync<AppSettings>(_settingsPath) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        await JsonFile.WriteAsync(_settingsPath, settings);
    }
}
