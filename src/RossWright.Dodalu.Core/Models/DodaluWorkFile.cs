using System.Globalization;

namespace RossWright.Dodalu.Core.Models;

/// <summary>Project-root <c>dodalu.work.json</c> — per-card effort estimates and work log.</summary>
public sealed class DodaluWorkFile
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Keyed by card id (e.g. 00022).</summary>
    public Dictionary<string, CardWorkLog> Cards { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public static DodaluWorkFile CreateEmpty() => new();
}

public sealed class CardWorkLog
{
    /// <summary>Initial remaining estimate. Locked in the UI once <see cref="Entries"/> is non-empty.</summary>
    public decimal? InitialEstimate { get; set; }

    public List<WorkEntry> Entries { get; set; } = [];

    public CardWorkLog Clone()
    {
        return new CardWorkLog
        {
            InitialEstimate = InitialEstimate,
            Entries = Entries.Select(entry => entry.Clone()).ToList()
        };
    }
}

public sealed class WorkEntry
{
    public string Id { get; set; } = "";

    /// <summary>Local calendar date <c>YYYY-MM-DD</c>.</summary>
    public string Date { get; set; } = "";

    /// <summary>Local time <c>HH:mm</c>, or null when the user did not provide a time.</summary>
    public string? Time { get; set; }

    public decimal Spent { get; set; }
    public decimal Remaining { get; set; }

    public WorkEntry Clone()
    {
        return new WorkEntry
        {
            Id = Id,
            Date = Date,
            Time = Time,
            Spent = Spent,
            Remaining = Remaining
        };
    }
}

/// <summary>Derived effort snapshot for one card.</summary>
public sealed record CardEffortSnapshot(
    string CardId,
    decimal Remaining,
    decimal SpentTotal,
    decimal? InitialEstimate,
    int EntryCount,
    DateOnly? LastWorkDate,
    TimeOnly? LastWorkTime,
    bool LastWorkHasTime);

/// <summary>Ordering and remaining helpers for work logs.</summary>
public static class CardWorkRules
{
    public static IEnumerable<WorkEntry> OrderChronologically(IEnumerable<WorkEntry> entries)
    {
        return entries
            .OrderBy(entry => entry.Date, StringComparer.Ordinal)
            .ThenBy(entry => SortKeyForTime(entry.Time));
    }

    public static WorkEntry? LatestEntry(CardWorkLog? log)
    {
        if (log?.Entries is not { Count: > 0 })
        {
            return null;
        }

        return OrderChronologically(log.Entries).LastOrDefault();
    }

    public static decimal RemainingOf(CardWorkLog? log)
    {
        var latest = LatestEntry(log);
        if (latest is not null)
        {
            return EffortFormat.Normalize(latest.Remaining);
        }

        if (log?.InitialEstimate is { } initial)
        {
            return EffortFormat.Normalize(initial);
        }

        return 0m;
    }

    public static decimal SpentTotalOf(CardWorkLog? log)
    {
        if (log?.Entries is not { Count: > 0 })
        {
            return 0m;
        }

        return EffortFormat.Normalize(log.Entries.Sum(entry => entry.Spent));
    }

    public static decimal PreviousRemainingForAutofill(CardWorkLog? log)
    {
        return RemainingOf(log);
    }

    public static decimal AutofillRemaining(decimal previousRemaining, decimal spent)
    {
        var next = previousRemaining - EffortFormat.Normalize(spent);
        return next < 0 ? 0m : EffortFormat.Normalize(next);
    }

    public static bool HasWorkEntries(CardWorkLog? log) =>
        log?.Entries is { Count: > 0 };

    /// <summary>True when an initial estimate or any work entry exists.</summary>
    public static bool HasEffortSet(CardWorkLog? log) =>
        log?.InitialEstimate is not null || HasWorkEntries(log);

    /// <summary>Spent + remaining (latest remaining / initial when no entries).</summary>
    public static decimal ProjectedOf(CardWorkLog? log) =>
        EffortFormat.Normalize(SpentTotalOf(log) + RemainingOf(log));

    public static bool TryParseDate(string? date, out DateOnly value)
    {
        return DateOnly.TryParseExact(
            date?.Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out value);
    }

    public static bool TryParseTime(string? time, out TimeOnly value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(time))
        {
            return false;
        }

        return TimeOnly.TryParseExact(
            time.Trim(),
            ["HH:mm", "H:mm"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out value);
    }

    public static string FormatDate(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string FormatTime(TimeOnly time) =>
        time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string NewEntryId() => Guid.NewGuid().ToString("N");

    /// <summary>Null time sorts as start-of-day (before any timed entry that day).</summary>
    private static string SortKeyForTime(string? time)
    {
        if (string.IsNullOrWhiteSpace(time))
        {
            return "00:00";
        }

        return TryParseTime(time, out var parsed)
            ? FormatTime(parsed)
            : "00:00";
    }

    public static CardEffortSnapshot Snapshot(string cardId, CardWorkLog? log)
    {
        var latest = LatestEntry(log);
        DateOnly? lastDate = null;
        TimeOnly? lastTime = null;
        var hasTime = false;
        if (latest is not null && TryParseDate(latest.Date, out var d))
        {
            lastDate = d;
            if (TryParseTime(latest.Time, out var t))
            {
                lastTime = t;
                hasTime = true;
            }
        }

        return new CardEffortSnapshot(
            cardId,
            RemainingOf(log),
            SpentTotalOf(log),
            log?.InitialEstimate is { } init ? EffortFormat.Normalize(init) : null,
            log?.Entries.Count ?? 0,
            lastDate,
            lastTime,
            hasTime);
    }
}
