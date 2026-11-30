using System.Text;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

internal static class DodaluLog
{
    private static readonly object Gate = new();

    public static string LogDirectory => DodaluLocalState.LogsDirectory;

    public static string CurrentLogPath => Path.Combine(LogDirectory, $"dodalu-{DateTimeOffset.Now:yyyyMMdd}.log");

    public static Task InfoAsync(string message, IReadOnlyDictionary<string, string?>? details = null)
    {
        Write("INFO", message, details);
        return Task.CompletedTask;
    }

    public static Task ErrorAsync(string message, Exception exception, IReadOnlyDictionary<string, string?>? details = null)
    {
        var merged = new Dictionary<string, string?>(details ?? new Dictionary<string, string?>())
        {
            ["exceptionType"] = exception.GetType().FullName,
            ["exceptionMessage"] = exception.Message,
            ["stackTrace"] = exception.StackTrace
        };

        Write("ERROR", message, merged);
        return Task.CompletedTask;
    }

    private static void Write(string level, string message, IReadOnlyDictionary<string, string?>? details)
    {
        var builder = new StringBuilder()
            .Append(DateTimeOffset.Now.ToString("O"))
            .Append(" [")
            .Append(level)
            .Append("] ")
            .Append(message);

        if (details is not null)
        {
            foreach (var (key, value) in details)
            {
                builder
                    .Append(" | ")
                    .Append(key)
                    .Append('=')
                    .Append(Sanitize(value));
            }
        }

        builder.AppendLine();

        lock (Gate)
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(CurrentLogPath, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    private static string Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "<empty>";
        }

        return value
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
    }
}
