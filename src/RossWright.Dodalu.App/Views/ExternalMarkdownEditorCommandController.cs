using System.Diagnostics;
using RossWright.Dodalu.App.Services;

namespace RossWright.Dodalu.App.Views;

public sealed class ExternalMarkdownEditorCommandController
{
    private readonly AppOptionsService _appOptions;
    private readonly Func<ProcessStartInfo, Process?> _startProcess;

    public ExternalMarkdownEditorCommandController(AppOptionsService appOptions)
        : this(appOptions, Process.Start)
    {
    }

    public ExternalMarkdownEditorCommandController(
        AppOptionsService appOptions,
        Func<ProcessStartInfo, Process?> startProcess)
    {
        _appOptions = appOptions;
        _startProcess = startProcess;
    }

    public async Task<ExternalMarkdownEditorCommandResult> OpenAsync(CardDocumentInfo? document)
    {
        if (document is null)
        {
            return ExternalMarkdownEditorCommandResult.NoDocument();
        }

        try
        {
            var settings = _appOptions.Current;
            var command = string.IsNullOrWhiteSpace(settings.ExternalMarkdownEditorCommand)
                ? "code"
                : settings.ExternalMarkdownEditorCommand.Trim();
            _startProcess(BuildEditorStartInfo(command, document.AbsolutePath));
            return ExternalMarkdownEditorCommandResult.Opened(document);
        }
        catch (Exception ex)
        {
            await DodaluLog.ErrorAsync("Could not open card document externally", ex, new Dictionary<string, string?>
            {
                ["path"] = document.AbsolutePath
            });
            return ExternalMarkdownEditorCommandResult.Failed(document, ex.Message);
        }
    }

    internal static ProcessStartInfo BuildEditorStartInfo(string command, string filePath)
    {
        var expanded = command.Contains("{file}", StringComparison.OrdinalIgnoreCase)
            ? command.Replace("{file}", QuoteArgument(filePath), StringComparison.OrdinalIgnoreCase)
            : $"{command} {QuoteArgument(filePath)}";
        var (fileName, arguments) = SplitCommand(expanded);
        return new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = true
        };
    }

    private static (string FileName, string Arguments) SplitCommand(string command)
    {
        command = command.Trim();
        if (command.Length == 0)
        {
            return ("code", "");
        }

        if (command[0] == '"')
        {
            var end = command.IndexOf('"', 1);
            while (end > 0 && command[end - 1] == '\\')
            {
                end = command.IndexOf('"', end + 1);
            }

            if (end > 0)
            {
                return (command[1..end], command[(end + 1)..].TrimStart());
            }
        }

        var split = command.IndexOf(' ');
        return split < 0
            ? (command, "")
            : (command[..split], command[(split + 1)..].TrimStart());
    }

    private static string QuoteArgument(string value)
    {
        return $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }
}

public sealed record ExternalMarkdownEditorCommandResult(
    ExternalMarkdownEditorCommandOutcome Outcome,
    CardDocumentInfo? Document,
    string? ErrorMessage)
{
    public static ExternalMarkdownEditorCommandResult Opened(CardDocumentInfo document)
    {
        return new ExternalMarkdownEditorCommandResult(
            ExternalMarkdownEditorCommandOutcome.Opened,
            document,
            ErrorMessage: null);
    }

    public static ExternalMarkdownEditorCommandResult NoDocument()
    {
        return new ExternalMarkdownEditorCommandResult(
            ExternalMarkdownEditorCommandOutcome.NoDocument,
            Document: null,
            ErrorMessage: null);
    }

    public static ExternalMarkdownEditorCommandResult Failed(CardDocumentInfo document, string errorMessage)
    {
        return new ExternalMarkdownEditorCommandResult(
            ExternalMarkdownEditorCommandOutcome.Failed,
            document,
            errorMessage);
    }
}

public enum ExternalMarkdownEditorCommandOutcome
{
    Opened,
    NoDocument,
    Failed
}
