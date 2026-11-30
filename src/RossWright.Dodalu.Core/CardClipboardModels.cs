using System.Text.Json;
using System.Text.Json.Serialization;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

/// <summary>Version constants for Dodalu card cut/copy clipboard payloads.</summary>
public static class CardClipboardFormats
{
    public const int CurrentVersion = 1;
}

public sealed class CardClipboardPayload
{
    [JsonPropertyName("v")]
    public int Version { get; set; } = CardClipboardFormats.CurrentVersion;

    /// <summary><c>copy</c> or <c>cut</c>.</summary>
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "copy";

    [JsonPropertyName("sourceProjectRoot")]
    public string SourceProjectRoot { get; set; } = "";

    [JsonPropertyName("sourceProjectId")]
    public string SourceProjectId { get; set; } = "";

    /// <summary>Top-level items (bucket children nested under <see cref="CardClipboardItem.Children"/>).</summary>
    [JsonPropertyName("items")]
    public List<CardClipboardItem> Items { get; set; } = [];

    [JsonPropertyName("tags")]
    public List<CardClipboardTag> Tags { get; set; } = [];

    [JsonIgnore]
    public bool IsCut => string.Equals(Mode, "cut", StringComparison.OrdinalIgnoreCase);

    public bool IsSameProject(string destinationProjectRoot) =>
        !string.IsNullOrWhiteSpace(SourceProjectRoot)
        && !string.IsNullOrWhiteSpace(destinationProjectRoot)
        && string.Equals(
            Path.GetFullPath(SourceProjectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(destinationProjectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    public static CardClipboardPayload? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var payload = JsonSerializer.Deserialize(json, CardClipboardJsonContext.Default.CardClipboardPayload);
            if (payload is null || payload.Items.Count == 0)
            {
                return null;
            }

            if (payload.Version < 1 || payload.Version > CardClipboardFormats.CurrentVersion)
            {
                return null;
            }

            return payload;
        }
        catch
        {
            return null;
        }
    }

    public string ToJson() =>
        JsonSerializer.Serialize(this, CardClipboardJsonContext.Default.CardClipboardPayload);

    public CardClipboardPayload CloneAsCopy()
    {
        var clone = TryParse(ToJson()) ?? new CardClipboardPayload();
        clone.Mode = "copy";
        return clone;
    }
}

public sealed class CardClipboardItem
{
    [JsonPropertyName("sourceId")]
    public string SourceId { get; set; } = "";

    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = CardKinds.Card;

    [JsonPropertyName("summary")]
    public string? Summary { get; set; }

    [JsonPropertyName("tagTitles")]
    public List<string> TagTitles { get; set; } = [];

    [JsonPropertyName("specMarkdown")]
    public string? SpecMarkdown { get; set; }

    [JsonPropertyName("hadSpec")]
    public bool HadSpec { get; set; }

    [JsonPropertyName("attachments")]
    public List<CardClipboardAttachment> Attachments { get; set; } = [];

    [JsonPropertyName("initialEstimate")]
    public decimal? InitialEstimate { get; set; }

    [JsonPropertyName("index")]
    public int Index { get; set; }

    [JsonPropertyName("children")]
    public List<CardClipboardItem> Children { get; set; } = [];
}

public sealed class CardClipboardAttachment
{
    [JsonPropertyName("relativePath")]
    public string RelativePath { get; set; } = "";

    [JsonPropertyName("absolutePath")]
    public string AbsolutePath { get; set; } = "";

    [JsonPropertyName("source")]
    public string? Source { get; set; }

    [JsonPropertyName("showOnFace")]
    public bool ShowOnFace { get; set; }

    [JsonPropertyName("isDirectory")]
    public bool IsDirectory { get; set; }
}

public sealed class CardClipboardTag
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("color")]
    public string Color { get; set; } = TagColorPalette.Default;
}

public sealed class CardClipboardPasteTarget
{
    public required CardParent Parent { get; init; }
    public string? BeforeCardId { get; init; }
}

public sealed class CardClipboardPasteResult
{
    public required bool Ok { get; init; }
    public string? Error { get; init; }
    public bool WasSameBoardMove { get; init; }
    public bool ConvertedCutToCopy { get; init; }
    public IReadOnlyList<string> CreatedCardIds { get; init; } = [];
    public IReadOnlyList<string> MovedCardIds { get; init; } = [];
    public IReadOnlyList<string> RemovedSourceIds { get; init; } = [];
    public IReadOnlyList<string> Failures { get; init; } = [];
    public long AttachmentBytesToCopy { get; init; }
}

[JsonSerializable(typeof(CardClipboardPayload))]
[JsonSourceGenerationOptions(WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
internal partial class CardClipboardJsonContext : JsonSerializerContext;
