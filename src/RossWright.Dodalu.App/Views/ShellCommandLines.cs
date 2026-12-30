namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Splits prose from shell commands the user is expected to run.
/// Every such command is shown with a copy icon, including when a dialog
/// only received the command inside its message.
/// </summary>
public static class ShellCommandLines
{
    public static ShellCommandSplit Split(string? message, string? copyText)
    {
        var commands = new List<string>();
        Append(commands, copyText);

        if (string.IsNullOrWhiteSpace(message))
        {
            return new ShellCommandSplit(string.Empty, commands);
        }

        var prose = new List<string>();
        foreach (var raw in message.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = raw.Trim();
            if (IsUserCommand(trimmed))
            {
                Add(commands, trimmed);
                continue;
            }

            prose.Add(raw.TrimEnd());
        }

        return new ShellCommandSplit(TrimBlankEdges(prose), commands);
    }

    public static bool IsUserCommand(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var text = line.Trim();
        return StartsWith(text, "sudo ")
            || StartsWith(text, "snap ")
            || StartsWith(text, "pkexec ")
            || StartsWith(text, "chmod ");
    }

    private static void Append(List<string> commands, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = raw.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            Add(commands, trimmed);
        }
    }

    private static void Add(List<string> commands, string command)
    {
        if (commands.Contains(command, StringComparer.Ordinal))
        {
            return;
        }

        commands.Add(command);
    }

    private static bool StartsWith(string text, string prefix) =>
        text.StartsWith(prefix, StringComparison.Ordinal);

    private static string TrimBlankEdges(List<string> lines)
    {
        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[0]))
        {
            lines.RemoveAt(0);
        }

        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return string.Join(Environment.NewLine, lines);
    }
}

public sealed record ShellCommandSplit(string Message, IReadOnlyList<string> Commands);
