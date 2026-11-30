using Avalonia.Input;
using Avalonia.Input.Platform;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.App.Services;

/// <summary>OS clipboard / drag-drop read/write for Dodalu card cut/copy payloads.</summary>
public sealed class CardClipboardUiService
{
    /// <summary>
    /// Cross-process string format. Avalonia 12 uses DataFormat application strings.
    /// Also mirrored as plain text with a magic prefix for hosts that only expose text.
    /// </summary>
    public static readonly DataFormat<string> CardsFormat =
        DataFormat.CreateStringApplicationFormat("x-dodalu-card-clipboard");

    /// <summary>
    /// Same-process only (<c>dodalu-card:{id}</c>) for in-board moves.
    /// Must not use an application format — those ride the OS DnD wire and break
    /// cross-window drops (destination treats them as local ids / rejects the drag).
    /// </summary>
    public static readonly DataFormat<string> LocalCardDragFormat =
        DataFormat.CreateInProcessFormat<string>("x-dodalu-card-drag");

    public const string TextPrefix = "DODALU_CARD_CLIPBOARD_V1\n";

    private readonly CardClipboardOperations _operations;

    public CardClipboardUiService(DodaluBoardStore? store = null)
    {
        _operations = new CardClipboardOperations(store ?? new DodaluBoardStore());
    }

    public CardClipboardOperations Operations => _operations;

    public async Task WriteAsync(IClipboard clipboard, CardClipboardPayload payload)
    {
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(payload);

        var transfer = new DataTransfer();
        PackPayload(transfer, payload, localCardDragText: null);
        await clipboard.SetDataAsync(transfer);
    }

    /// <summary>
    /// Packs clipboard JSON for drag-drop. Optionally keeps a local
    /// <paramref name="localCardDragText"/> (<c>dodalu-card:…</c>) for same-board moves.
    /// </summary>
    public static void PackPayload(
        DataTransfer transfer,
        CardClipboardPayload payload,
        string? localCardDragText)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        ArgumentNullException.ThrowIfNull(payload);

        var json = payload.ToJson();
        // Text first so XDND / foreign apps see text/plain in the primary format slots.
        transfer.Add(DataTransferItem.Create(DataFormat.Text, TextPrefix + json));
        transfer.Add(DataTransferItem.Create(CardsFormat, json));
        if (!string.IsNullOrWhiteSpace(localCardDragText))
        {
            transfer.Add(DataTransferItem.Create(LocalCardDragFormat, localCardDragText));
        }
    }

    public async Task<CardClipboardPayload?> TryReadAsync(IClipboard clipboard)
    {
        ArgumentNullException.ThrowIfNull(clipboard);

        try
        {
            using var transfer = await clipboard.TryGetDataAsync();
            if (transfer is not null)
            {
                var fromTransfer = await TryReadFromAsyncDataTransferAsync(transfer);
                if (fromTransfer is not null)
                {
                    return fromTransfer;
                }
            }
        }
        catch
        {
            // Fall through to text-only path.
        }

        try
        {
            var text = await clipboard.TryGetTextAsync();
            return TryParseText(text);
        }
        catch
        {
            // Ignore.
        }

        return null;
    }

    /// <summary>Sync read from a drag-drop <see cref="IDataTransfer"/>.</summary>
    public static CardClipboardPayload? TryReadFromDataTransfer(IDataTransfer? dataTransfer)
    {
        if (dataTransfer is null)
        {
            return null;
        }

        try
        {
            // Prefer plain text — that is what foreign apps and Avalonia TextBoxes receive.
            var fromText = TryParseText(dataTransfer.TryGetText());
            if (fromText is not null)
            {
                return fromText;
            }

            if (dataTransfer.Contains(CardsFormat))
            {
                var custom = dataTransfer.TryGetValue(CardsFormat);
                return CardClipboardPayload.TryParse(custom);
            }
        }
        catch
        {
            // Ignore.
        }

        return null;
    }

    /// <summary>Local move id from drag data (<c>dodalu-card:{id}</c>), if present.</summary>
    public static string? TryGetLocalCardDragText(IDataTransfer? dataTransfer)
    {
        if (dataTransfer is null)
        {
            return null;
        }

        try
        {
            if (dataTransfer.Contains(LocalCardDragFormat))
            {
                var local = dataTransfer.TryGetValue(LocalCardDragFormat);
                if (!string.IsNullOrWhiteSpace(local))
                {
                    return local;
                }
            }
        }
        catch
        {
            // Fall through.
        }

        try
        {
            var text = dataTransfer.TryGetText();
            if (!string.IsNullOrWhiteSpace(text)
                && text.StartsWith("dodalu-card:", StringComparison.OrdinalIgnoreCase))
            {
                return text;
            }
        }
        catch
        {
            // Ignore.
        }

        return null;
    }

    public static bool CanAcceptCardClipboardDrag(IDataTransfer? dataTransfer)
    {
        if (dataTransfer is null)
        {
            return false;
        }

        try
        {
            // In-process local move id (never on the OS wire).
            if (dataTransfer.Contains(LocalCardDragFormat))
            {
                return true;
            }

            if (dataTransfer.Contains(CardsFormat))
            {
                return true;
            }

            foreach (var format in dataTransfer.Formats)
            {
                var id = format.Identifier ?? "";
                if (id.Contains("dodalu-card-clipboard", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // Text payloads: only Dodalu card clipboard text — not stage column
            // drags (dodalu-column:…) or other plain text.
            if (dataTransfer.Contains(DataFormat.Text))
            {
                var text = dataTransfer.TryGetText();
                return !string.IsNullOrWhiteSpace(text)
                    && text.StartsWith(TextPrefix, StringComparison.Ordinal);
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<CardClipboardPayload?> TryReadFromAsyncDataTransferAsync(
        IAsyncDataTransfer transfer)
    {
        var custom = await transfer.TryGetValueAsync(CardsFormat);
        var fromCustom = CardClipboardPayload.TryParse(custom);
        if (fromCustom is not null)
        {
            return fromCustom;
        }

        var text = await transfer.TryGetTextAsync();
        return TryParseText(text);
    }

    private static CardClipboardPayload? TryParseText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)
            || !text.StartsWith(TextPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        return CardClipboardPayload.TryParse(text[TextPrefix.Length..]);
    }

}
