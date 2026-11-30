namespace RossWright.Dodalu.App.Services;

public enum McpClientKind
{
    Codex,
    Cursor,
    Copilot,
    Claude
}

public static class McpClientKindNames
{
    public const string Codex = "codex";
    public const string Cursor = "cursor";
    public const string Copilot = "copilot";
    public const string Claude = "claude";

    public static string ToSettingsName(McpClientKind kind)
    {
        return kind switch
        {
            McpClientKind.Codex => Codex,
            McpClientKind.Cursor => Cursor,
            McpClientKind.Copilot => Copilot,
            McpClientKind.Claude => Claude,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    public static bool TryParse(string? value, out McpClientKind kind)
    {
        kind = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case Codex:
                kind = McpClientKind.Codex;
                return true;
            case Cursor:
                kind = McpClientKind.Cursor;
                return true;
            case Copilot:
            case "vscode":
            case "vs-code":
                kind = McpClientKind.Copilot;
                return true;
            case Claude:
                kind = McpClientKind.Claude;
                return true;
            default:
                return false;
        }
    }

    public static IReadOnlyList<McpClientKind> ParseMany(IEnumerable<string>? values)
    {
        var kinds = new List<McpClientKind>();
        if (values is null)
        {
            return kinds;
        }

        foreach (var value in values)
        {
            if (TryParse(value, out var kind) && !kinds.Contains(kind))
            {
                kinds.Add(kind);
            }
        }

        return kinds;
    }
}
