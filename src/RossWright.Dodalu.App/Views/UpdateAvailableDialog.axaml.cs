using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using RossWright.Dodalu.App.Services.Updates;

namespace RossWright.Dodalu.App.Views;

public enum UpdatePromptOutcome
{
    Skip,
    SaveInstaller,
    UpdateOnExit,
    UpdateNow
}

public sealed partial class UpdateAvailableDialog : Window
{
    private const string ProductWebsiteUrl = "https://www.dodalu.com";

    public UpdateAvailableDialog()
        : this(new AppUpdateInfo("0.0.0", null, false), canApply: true, canSaveInstaller: false)
    {
    }

    public UpdateAvailableDialog(AppUpdateInfo update, bool canApply, bool canSaveInstaller = false)
    {
        AvaloniaXamlLoader.Load(this);
        this.FindControl<TextBlock>("MessageText")!.Text = canApply
            ? $"Dodalu {update.Version} is available (you have an older build)."
            : $"Dodalu {update.Version} is available. This copy cannot install it automatically.";
        this.FindControl<TextBlock>("HelpText")!.Text = canApply
            ? "Update now downloads and restarts. Update on exit downloads now and applies when the last Dodalu window closes (Linux .deb installs may ask for a password). Skip leaves you on this version until the next check."
            : canSaveInstaller
                ? "Save installer downloads the new file to a folder you choose. Dodalu will not run it — install it yourself when you are ready. You can also get it from dodalu.com, or skip until the next check."
                : "Download the new build from dodalu.com, or skip and we'll mention it again the next time you check.";

        var skip = this.FindControl<Button>("SkipButton")!;
        var save = this.FindControl<Button>("SaveInstallerButton")!;
        var website = this.FindControl<Button>("WebsiteButton")!;
        var exit = this.FindControl<Button>("ExitButton")!;
        var updateNow = this.FindControl<Button>("UpdateButton")!;
        skip.Content = canApply ? "Skip for now" : "OK";
        skip.Click += (_, _) => Close(UpdatePromptOutcome.Skip);
        save.IsVisible = !canApply && canSaveInstaller;
        save.Click += (_, _) => Close(UpdatePromptOutcome.SaveInstaller);
        website.IsVisible = !canApply;
        website.Click += (_, _) => OpenProductWebsite();
        exit.IsVisible = canApply;
        updateNow.IsVisible = canApply;
        exit.Click += (_, _) => Close(UpdatePromptOutcome.UpdateOnExit);
        updateNow.Click += (_, _) => Close(UpdatePromptOutcome.UpdateNow);
    }

    public static async Task<UpdatePromptOutcome> ShowAsync(
        Window owner,
        AppUpdateInfo update,
        bool canApply,
        bool canSaveInstaller = false)
    {
        var dialog = new UpdateAvailableDialog(update, canApply, canSaveInstaller);
        return await dialog.ShowDialog<UpdatePromptOutcome?>(owner) ?? UpdatePromptOutcome.Skip;
    }

    private static void OpenProductWebsite()
    {
        try
        {
            Process.Start(new ProcessStartInfo(ProductWebsiteUrl) { UseShellExecute = true });
        }
        catch
        {
            // Best effort — website is optional.
        }
    }
}
