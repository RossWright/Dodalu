using System.Text.Json;
using Avalonia;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>
/// Cross-process card drop when Avalonia/XDND never delivers Drop into the
/// destination window (common under XWayland: DragOver hit-tests miss → source
/// never sends XdndDrop). Source records the release screen point; destination
/// claims if that point lies in its client area.
/// </summary>
public static class CardCrossInstanceDragBridge
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public static string SessionPath =>
        Path.Combine(DodaluLocalState.Root, "card-drag-session.json");

    public static string GhostDirectory =>
        Path.Combine(DodaluLocalState.Root, "card-drag-ghosts");

    public static void Begin(CardClipboardPayload payload, string? ghostPngPath = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        Directory.CreateDirectory(DodaluLocalState.Root);
        WriteAtomic(new SessionDto
        {
            SourceProcessId = Environment.ProcessId,
            PayloadJson = payload.ToJson(),
            StartedUtcTicks = DateTimeOffset.UtcNow.UtcTicks,
            GhostPngPath = ghostPngPath
        });
    }

    public static void SignalReleased(int screenX, int screenY)
    {
        if (!TryRead(out var session) || session.SourceProcessId != Environment.ProcessId)
        {
            return;
        }

        session.ReleasedUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        session.ReleaseScreenX = screenX;
        session.ReleaseScreenY = screenY;
        WriteAtomic(session);
    }

    public static void EndIfOwned()
    {
        if (!TryRead(out var session) || session.SourceProcessId != Environment.ProcessId)
        {
            return;
        }

        TryDelete();
    }

    public static bool TryGetForeignSession(out CardClipboardPayload? payload, out SessionInfo info)
    {
        payload = null;
        info = default;
        if (!TryRead(out var session) || session.SourceProcessId == Environment.ProcessId)
        {
            return false;
        }

        var started = new DateTimeOffset(session.StartedUtcTicks, TimeSpan.Zero);
        if (DateTimeOffset.UtcNow - started > TimeSpan.FromSeconds(90))
        {
            return false;
        }

        payload = CardClipboardPayload.TryParse(session.PayloadJson);
        if (payload is null)
        {
            return false;
        }

        var released = session.ReleasedUtcTicks is long ticks
            && DateTimeOffset.UtcNow - new DateTimeOffset(ticks, TimeSpan.Zero) < TimeSpan.FromSeconds(3);

        info = new SessionInfo(
            session.SourceProcessId,
            released,
            session.ReleaseScreenX,
            session.ReleaseScreenY,
            session.GhostPngPath);
        return true;
    }

    public static bool TryClaimReleased(out CardClipboardPayload? payload, out PixelPoint releaseScreen)
    {
        payload = null;
        releaseScreen = default;
        try
        {
            Directory.CreateDirectory(DodaluLocalState.Root);
            using var stream = new FileStream(
                SessionPath,
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.None);
            var session = ReadFromStream(stream);
            if (session is null
                || session.SourceProcessId == Environment.ProcessId
                || session.ReleasedUtcTicks is not long ticks)
            {
                return false;
            }

            if (DateTimeOffset.UtcNow - new DateTimeOffset(ticks, TimeSpan.Zero) > TimeSpan.FromSeconds(3))
            {
                return false;
            }

            payload = CardClipboardPayload.TryParse(session.PayloadJson);
            if (payload is null)
            {
                return false;
            }

            releaseScreen = new PixelPoint(session.ReleaseScreenX, session.ReleaseScreenY);
            var ghostPath = session.GhostPngPath;
            stream.SetLength(0);
            TryDeleteGhostFile(ghostPath);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }

    public readonly record struct SessionInfo(
        int SourceProcessId,
        bool Released,
        int ReleaseScreenX,
        int ReleaseScreenY,
        string? GhostPngPath);

    private static bool TryRead(out SessionDto session)
    {
        session = null!;
        try
        {
            if (!File.Exists(SessionPath))
            {
                return false;
            }

            var parsed = JsonSerializer.Deserialize<SessionDto>(File.ReadAllText(SessionPath), JsonOptions);
            if (parsed is null || string.IsNullOrWhiteSpace(parsed.PayloadJson))
            {
                return false;
            }

            session = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static SessionDto? ReadFromStream(FileStream stream)
    {
        if (stream.Length == 0)
        {
            return null;
        }

        stream.Position = 0;
        return JsonSerializer.Deserialize<SessionDto>(stream, JsonOptions);
    }

    private static void WriteAtomic(SessionDto session)
    {
        var json = JsonSerializer.Serialize(session, JsonOptions);
        var temp = SessionPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, SessionPath, overwrite: true);
    }

    private static void TryDelete()
    {
        string? ghostPath = null;
        try
        {
            if (TryRead(out var session))
            {
                ghostPath = session.GhostPngPath;
            }
        }
        catch
        {
            // Ignore.
        }

        try
        {
            if (File.Exists(SessionPath))
            {
                File.Delete(SessionPath);
            }
        }
        catch
        {
            // Ignore.
        }

        TryDeleteGhostFile(ghostPath);
    }

    public static void TryDeleteGhostFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore.
        }
    }

    private sealed class SessionDto
    {
        public int SourceProcessId { get; set; }
        public string PayloadJson { get; set; } = "";
        public long StartedUtcTicks { get; set; }
        public long? ReleasedUtcTicks { get; set; }
        public int ReleaseScreenX { get; set; }
        public int ReleaseScreenY { get; set; }
        public string? GhostPngPath { get; set; }
    }
}
