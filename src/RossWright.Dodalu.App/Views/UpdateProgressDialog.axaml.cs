using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Non-dismissible progress UI while a Velopack download/apply is running.
/// Keeps the user from staring at a blank main window during a large download.
/// </summary>
public sealed partial class UpdateProgressDialog : Window
{
    private readonly TextBlock _statusText;
    private readonly TextBlock _detailText;
    private readonly ProgressBar _progressBar;

    public UpdateProgressDialog()
    {
        AvaloniaXamlLoader.Load(this);
        _statusText = this.FindControl<TextBlock>("StatusText")!;
        _detailText = this.FindControl<TextBlock>("DetailText")!;
        _progressBar = this.FindControl<ProgressBar>("ProgressBar")!;
        Closing += (_, e) =>
        {
            // Block Alt+F4 / chrome close while work is in flight.
            if (!AllowClose)
            {
                e.Cancel = true;
            }
        };
    }

    public bool AllowClose { get; set; }

    public void SetStatus(string status, string? detail = null)
    {
        void Apply()
        {
            _statusText.Text = status;
            _detailText.Text = detail ?? "";
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            Apply();
        }
        else
        {
            Dispatcher.UIThread.Post(Apply);
        }
    }

    public void SetDownloadProgress(int percent)
    {
        void Apply()
        {
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = Math.Clamp(percent, 0, 100);
            _detailText.Text = $"{percent}%";
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            Apply();
        }
        else
        {
            Dispatcher.UIThread.Post(Apply);
        }
    }

    public void SetIndeterminate(string status, string? detail = null)
    {
        void Apply()
        {
            _statusText.Text = status;
            _detailText.Text = detail ?? "";
            _progressBar.IsIndeterminate = true;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            Apply();
        }
        else
        {
            Dispatcher.UIThread.Post(Apply);
        }
    }

    /// <summary>
    /// Shows a modal progress dialog, runs <paramref name="work"/>, then closes.
    /// </summary>
    public static async Task RunAsync(Window owner, string initialStatus, Func<UpdateProgressDialog, Task> work)
    {
        var dialog = new UpdateProgressDialog();
        dialog.SetIndeterminate(initialStatus);

        var showTask = dialog.ShowDialog(owner);
        // Let the dialog paint before heavy work starts.
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        try
        {
            await work(dialog);
        }
        finally
        {
            dialog.AllowClose = true;
            dialog.Close();
            try
            {
                await showTask;
            }
            catch
            {
                // Owner may already be shutting down for ApplyAndRestart.
            }
        }
    }
}
