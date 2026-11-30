using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Editing;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Tab-order and spatial (arrow-key) focus among buttons and custom keyboard
/// targets. Typing surfaces keep their own arrows.
/// </summary>
internal static class KeyboardFocusNavigation
{
    public const string TargetClass = "dodalu-kb";

    public static bool IsActivateKey(Key key) =>
        key is Key.Enter or Key.Return or Key.Space;

    public static bool IsArrowKey(Key key) =>
        key is Key.Left or Key.Right or Key.Up or Key.Down;

    public static void MarkTarget(Control control, Action? activate = null) =>
        MarkTarget(control, activate is null ? null : _ => activate());

    public static void MarkTarget(Control control, Action<KeyEventArgs>? activate)
    {
        control.Focusable = true;
        KeyboardNavigation.SetIsTabStop(control, true);
        if (!control.Classes.Contains(TargetClass))
        {
            control.Classes.Add(TargetClass);
        }

        control.FocusAdorner = null;
        if (activate is null)
        {
            return;
        }

        control.AddHandler(
            InputElement.KeyDownEvent,
            (_, args) =>
            {
                if (!IsActivateKey(args.Key) || !IsSelfFocused(control))
                {
                    return;
                }

                if ((args.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) != 0)
                {
                    return;
                }

                activate(args);
                args.Handled = true;
            },
            RoutingStrategies.Bubble);
    }

    public static void ScheduleFocusInto(Control root)
    {
        Dispatcher.UIThread.Post(
            () => TryFocusInto(root),
            DispatcherPriority.Loaded);
    }

    public static bool TryFocusInto(Control root)
    {
        if (!root.IsAttachedToVisualTree())
        {
            return false;
        }

        foreach (var box in EnumerateVisible(root).OfType<TextBox>().Where(IsUsableField))
        {
            box.Focus();
            box.SelectAll();
            return true;
        }

        foreach (var editor in EnumerateVisible(root).OfType<TextEditor>().Where(editor => editor.IsEnabled))
        {
            editor.Focus();
            return true;
        }

        if (TryFocusFirst(root))
        {
            return true;
        }

        root.Focusable = true;
        return root.Focus();
    }

    public static bool TryHandleArrowKey(Control root, KeyEventArgs args, Func<Control, bool>? filter = null)
    {
        if (!IsArrowKey(args.Key) || args.Handled)
        {
            return false;
        }

        var focused = GetFocusedElement(root);
        if (IsTypingSurface(focused))
        {
            return false;
        }

        var scope = LightDismissPopupHelper.FindContainingContent(focused as Visual) ?? root;
        var targets = CollectTargets(scope);
        if (filter is not null)
        {
            targets = targets.Where(filter).ToList();
        }
        if (targets.Count == 0)
        {
            return false;
        }

        var current = IndexOfTarget(targets, focused as Visual);
        var nextIndex = current < 0
            ? DefaultIndex(targets, args.Key)
            : FindSpatialNeighborIndex(CaptureBounds(scope, targets), current, args.Key);
        if (nextIndex < 0 || nextIndex == current)
        {
            return false;
        }

        var next = targets[nextIndex];
        next.Focus();
        next.BringIntoView();
        args.Handled = true;
        return true;
    }

    public static bool TryFocusFirst(Control root)
    {
        var first = CollectTargets(root).FirstOrDefault();
        if (first is null)
        {
            return false;
        }

        first.Focus();
        first.BringIntoView();
        return true;
    }

    public static IReadOnlyList<Control> CollectTargets(Control root)
    {
        var list = new List<Control>();
        Collect(root, list);
        return list;
    }

    /// <summary>
    /// Pick the neighbor in <paramref name="key"/> direction. Rects are in a
    /// shared coordinate space. Returns <c>-1</c> when none.
    /// </summary>
    internal static int FindSpatialNeighborIndex(IReadOnlyList<Rect> rects, int current, Key key)
    {
        if (current < 0 || current >= rects.Count)
        {
            return -1;
        }

        var from = rects[current];
        var best = -1;
        var bestScore = double.PositiveInfinity;
        for (var i = 0; i < rects.Count; i++)
        {
            if (i == current)
            {
                continue;
            }

            var to = rects[i];
            if (!IsInDirection(from, to, key))
            {
                continue;
            }

            var score = DirectionScore(from, to, key);
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best;
    }

    internal static bool IsTypingSurface(IInputElement? element)
    {
        for (var current = element as Visual; current is not null; current = current.GetVisualParent())
        {
            if (current is TextBox or NumericUpDown or Slider or ComboBox or TextEditor or TextArea)
            {
                return true;
            }
        }

        return false;
    }

    private static void Collect(Control node, List<Control> list)
    {
        if (!node.IsVisible || !node.IsEnabled)
        {
            return;
        }

        if (IsTarget(node))
        {
            list.Add(node);
        }

        foreach (var child in node.GetVisualChildren().OfType<Control>())
        {
            Collect(child, list);
        }
    }

    private static bool IsTarget(Control control)
    {
        if (!control.Focusable || !control.IsEnabled || !KeyboardNavigation.GetIsTabStop(control))
        {
            return false;
        }

        if (control is RepeatButton)
        {
            return false;
        }

        return control is Button or ToggleButton or CheckBox
            || control.Classes.Contains(TargetClass);
    }

    private static int IndexOfTarget(IReadOnlyList<Control> targets, Visual? focused)
    {
        if (focused is null)
        {
            return -1;
        }

        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (ReferenceEquals(target, focused) || target.IsVisualAncestorOf(focused))
            {
                return i;
            }
        }

        return -1;
    }

    private static int DefaultIndex(IReadOnlyList<Control> targets, Key key) =>
        key is Key.Left or Key.Up ? targets.Count - 1 : 0;

    private static IReadOnlyList<Rect> CaptureBounds(Control root, IReadOnlyList<Control> targets)
    {
        var rects = new Rect[targets.Count];
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            var origin = target.TranslatePoint(default, root);
            rects[i] = origin is { } point
                ? new Rect(point, target.Bounds.Size)
                : target.Bounds;
        }

        return rects;
    }

    private static bool IsInDirection(Rect from, Rect to, Key key)
    {
        var fromCenter = from.Center;
        var toCenter = to.Center;
        return key switch
        {
            Key.Right => toCenter.X > fromCenter.X + 1,
            Key.Left => toCenter.X < fromCenter.X - 1,
            Key.Down => toCenter.Y > fromCenter.Y + 1,
            Key.Up => toCenter.Y < fromCenter.Y - 1,
            _ => false
        };
    }

    private static double DirectionScore(Rect from, Rect to, Key key)
    {
        var primary = key switch
        {
            Key.Right => Math.Max(0, to.X - from.Right) + Math.Max(0, to.Center.X - from.Center.X) * 0.15,
            Key.Left => Math.Max(0, from.X - to.Right) + Math.Max(0, from.Center.X - to.Center.X) * 0.15,
            Key.Down => Math.Max(0, to.Y - from.Bottom) + Math.Max(0, to.Center.Y - from.Center.Y) * 0.15,
            Key.Up => Math.Max(0, from.Y - to.Bottom) + Math.Max(0, from.Center.Y - to.Center.Y) * 0.15,
            _ => double.PositiveInfinity
        };
        var orthogonal = key is Key.Left or Key.Right
            ? OrthogonalGap(from.Top, from.Bottom, to.Top, to.Bottom)
            : OrthogonalGap(from.Left, from.Right, to.Left, to.Right);
        return primary + orthogonal * 3;
    }

    private static double OrthogonalGap(double fromStart, double fromEnd, double toStart, double toEnd)
    {
        var overlap = Math.Min(fromEnd, toEnd) - Math.Max(fromStart, toStart);
        return overlap > 0 ? 0 : Math.Min(Math.Abs(toStart - fromEnd), Math.Abs(fromStart - toEnd));
    }

    private static IEnumerable<Control> EnumerateVisible(Control root)
    {
        foreach (var visual in root.GetVisualDescendants().OfType<Control>())
        {
            if (visual.IsVisible && visual.IsEnabled)
            {
                yield return visual;
            }
        }
    }

    private static bool IsUsableField(TextBox box) =>
        box.IsVisible && box.IsEnabled && box.Focusable && !box.IsReadOnly;

    private static IInputElement? GetFocusedElement(Control root) =>
        TopLevel.GetTopLevel(root)?.FocusManager?.GetFocusedElement();

    private static bool IsSelfFocused(Control control) =>
        ReferenceEquals(GetFocusedElement(control), control);
}
