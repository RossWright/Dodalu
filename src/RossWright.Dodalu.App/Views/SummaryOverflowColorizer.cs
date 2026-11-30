using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Views;

/// <summary>Paints summary characters past the board display limit in red.</summary>
internal sealed class SummaryOverflowColorizer : DocumentColorizingTransformer
{
    private int _limit = DodaluState.DefaultSummaryDisplayLength;
    private IBrush _overBrush = Brushes.IndianRed;

    public int Limit
    {
        get => _limit;
        set => _limit = Math.Max(0, value);
    }

    public IBrush OverBrush
    {
        get => _overBrush;
        set => _overBrush = value ?? Brushes.IndianRed;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        if (line.EndOffset <= _limit)
        {
            return;
        }

        var start = Math.Max(line.Offset, _limit);
        ChangeLinePart(
            start,
            line.EndOffset,
            element => element.TextRunProperties.SetForegroundBrush(_overBrush));
    }
}
