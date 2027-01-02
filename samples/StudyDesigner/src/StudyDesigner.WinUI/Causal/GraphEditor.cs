// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Layout;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using StudyDesigner.Core.Causal;
using Windows.System;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI.Causal;

/// <summary>
/// Draws the graph and lets a person change it. The canvas takes every press and asks <see cref="GraphDrawing"/> what is there. Each
/// variable and effect is also a button that no pointer reaches, so that a keyboard and a screen reader can use it.
/// </summary>
internal sealed class GraphEditor : Component<GraphEditorProps>
{
    private const double Step = 0.02;
    private const double HandleSize = 9;

    public override Element Render()
    {
        var (shown, show) = UseState<GraphGesture?>(null);
        var (hovered, setHovered) = UseState<int?>(null);
        var (selection, palette) = (Props.Selection, Props.Palette);
        var brushes = UseMemo(() => new Dictionary<Rgba32, SolidColorBrush>(), palette);

        // A pointer can move again before the last move is on the screen, so the handlers do not use the state.
        var held = UseRef<GraphGesture?>(null);
        var buttons = UseRef(new Dictionary<(int From, int? To), ElementRef>());
        var focusNext = UseRef(false);

        // The keyboard goes on with what the pointer did last. The button of a new arrow exists only after it is on the screen.
        // An undo can also take away the button that has the keyboard, and WinUI would go on with the next one on the page. The graph
        // has the keyboard after that, until something is selected.
        var focused = GetFocused();
        UseEffect(() =>
        {
            if (focusNext.Current || (focused is not null
                && (ReferenceEquals(focused, Props.Graph.Current) || !ReferenceEquals(GetFocused(), focused))))
            {
                focusNext.Current = false;
                Focus(selection, FocusState.Programmatic);
            }
        }, shown, selection, Props.Inputs);

        // An arrow key can move a variable out of view. The canvas must not scroll under a pointer, so a drag does not do this.
        var moved = UseRef<int?>(null);
        UseEffect(() =>
        {
            if (moved.Current is { } id && buttons.Current.TryGetValue((id, null), out var button) && button.Current is { } box)
            {
                box.UpdateLayout();
                box.StartBringIntoView(new()
                {
                    AnimationDesired = false,
                    TargetRect = new(-HandleSize, -HandleSize, GraphDrawing.BoxWidth + (2 * HandleSize),
                        GraphDrawing.BoxHeight + (2 * HandleSize)),
                });
            }

            moved.Current = null;
        }, Props.Inputs);

        var placed = GraphDrawing.Create(Props.Inputs, Props.Analysis, Props.Width);
        var inputs = shown?.Preview(placed, Props.Inputs) ?? Props.Inputs;
        var pulled = shown?.GetArrow(placed);
        var added = pulled is { From: { } from, To: { } to } ? (from, to)
            : selection is { Part: GraphPart.NewArrow, From: { } newFrom, To: { } newTo } ? (newFrom, newTo)
            : ((int From, int To)?)null;
        var drawing = GraphDrawing.Create(inputs, Props.Analysis, Props.Width, added);
        var highlighted = selection.Part is GraphPart.Variable or GraphPart.NewArrow ? selection.From : null;

        List<Element> parts = [.. drawing.Arrows.SelectMany(DrawArrow)];
        if (shown is not null && pulled is not null && added is null)
        {
            parts.Add(DrawPull(shown, pulled));
        }

        parts.AddRange(drawing.Variables.SelectMany(DrawVariable));
        parts.AddRange(drawing.Labeled.Select(DrawLabel));
        parts.AddRange(GetHandles().Select((place, i) => Ellipse().Fill(Brush(palette.Box))
            .Set(ellipse => (ellipse.Stroke, ellipse.StrokeThickness) = (Brush(palette.Accent), 2))
            .Width(HandleSize).Height(HandleSize).Canvas(place.X - (HandleSize / 2), place.Y - (HandleSize / 2))
            .IsHitTestVisible(false).WithKey($"handle {i}")));

        // Without its manipulation mode, a finger on the graph would scroll the page.
        var canvas = Canvas([.. parts]).Width(drawing.Width).Height(drawing.Height).Background(Brush(palette.Canvas))
            .Set(static canvas =>
            {
                canvas.ManipulationMode = ManipulationModes.None;
                (canvas.IsTabStop, canvas.UseSystemFocusVisuals) = (true, true);
            })
            .OnPointerPressed(Press).OnPointerMoved(Drag).OnPointerReleased(Release)
            .OnPointerExited((_, _) => setHovered(null))
            .OnPointerCanceled((_, _) => Drop()).OnPointerCaptureLost((_, _) => Drop())
            .AutomationName("The graph").Ref(Props.Graph);
        var framed = Border(canvas).CornerRadius(6).WithBorder(Theme.CardStroke);
        return VStack(8,
            FlexRow([.. drawing.Legend.Select(entry => HStack(6,
                Rectangle().Fill(Brush(palette[entry.Kind])).Width(16).Height(entry.Kind == ArrowKind.Other ? 2 : 3)
                    .VAlign(VerticalAlignment.Center),
                Parts.Note(entry.Text)).WithKey(entry.Text))]) with
            {
                Wrap = FlexWrap.Wrap,
                ColumnGap = 16,
                RowGap = 4,
            },
            Props.Width >= drawing.Width
                ? framed
                : ScrollView(framed).ContentOrientation(Microsoft.UI.Xaml.Controls.ScrollingContentOrientation.Horizontal),
            Parts.Note("Drag from the edge of a variable to add an arrow. The arrow keys move a variable, and Delete removes it."));

        SolidColorBrush Brush(Rgba32 color)
        {
            if (!brushes.TryGetValue(color, out var brush))
            {
                brushes.Add(color, brush = Parts.ToBrush(color));
            }

            return brush;
        }

        void Press(object sender, PointerRoutedEventArgs e)
        {
            var surface = (UIElement)sender;
            var point = e.GetCurrentPoint(surface);
            if (!point.Properties.IsLeftButtonPressed)
            {
                return;
            }

            var grip = placed.GetGrip(point.Position.X, point.Position.Y, selection);
            var pressed = GraphGesture.Select(grip);
            Props.Select(pressed);
            Focus(pressed, FocusState.Pointer);
            if (grip is not null && grip.Kind != GripKind.Arrow && surface.CapturePointer(e.Pointer))
            {
                setHovered(null);
                held.Current = new(grip, point.Position.X, point.Position.Y);
                show(held.Current);
            }

            e.Handled = true;
        }

        void Drag(object sender, PointerRoutedEventArgs e)
        {
            var place = e.GetCurrentPoint((UIElement)sender).Position;
            if (held.Current is { } gesture)
            {
                held.Current = gesture.MoveTo(place.X, place.Y);
                show(held.Current);
            }
            else
            {
                setHovered(placed.GetGrip(place.X, place.Y, GraphSelection.None) is { Kind: GripKind.Variable or GripKind.Edge } grip
                    ? grip.From
                    : null);
            }
        }

        void Release(object sender, PointerRoutedEventArgs e)
        {
            var gesture = held.Current;
            Drop();
            ((UIElement)sender).ReleasePointerCapture(e.Pointer);
            if (gesture is { HasMoved: true })
            {
                focusNext.Current = true;
                Props.Edit(old => gesture.Finish(placed, old).Inputs);
                Props.Select(gesture.Finish(placed, Props.Inputs).Selection);
            }
        }

        void Drop()
        {
            held.Current = null;
            show(null);
        }

        // A new arrow has no button, so the keyboard stays at its cause. With nothing selected, it stays at the graph.
        void Focus(GraphSelection selected, FocusState state)
        {
            var to = selected.Part == GraphPart.Arrow ? selected.To : null;
            if (selected.From is not { } from || !buttons.Current.TryGetValue((from, to), out var button)
                || button.Current?.Focus(state) != true)
            {
                Props.Graph.Current?.Focus(state);
            }
        }

        // What has the keyboard, if it is in the card.
        DependencyObject? GetFocused()
        {
            if (Props.Card.Current is not { XamlRoot: { } root } card)
            {
                return null;
            }

            var element = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as DependencyObject;
            for (var part = element; part is not null; part = VisualTreeHelper.GetParent(part))
            {
                if (ReferenceEquals(part, card))
                {
                    return element;
                }
            }

            return null;
        }

        ElementRef GetButton(int from, int? to)
        {
            if (!buttons.Current.TryGetValue((from, to), out var button))
            {
                buttons.Current.Add((from, to), button = new());
            }

            return button;
        }

        IEnumerable<Element> DrawArrow(DrawnArrow arrow)
        {
            var brush = Brush(palette[arrow.Kind]);
            var line = Path2D().Stroke(brush).StrokeThickness(arrow.Width) with
            {
                PathDataString = Invariant($"M{arrow.Start.X:F1},{arrow.Start.Y:F1} L{arrow.End.X:F1},{arrow.End.Y:F1}"),
            };
            yield return (arrow.IsNew ? line.StrokeDashArray(7 / arrow.Width, 5 / arrow.Width) : line)
                .IsHitTestVisible(false).WithKey($"line {arrow.From} {arrow.To} {arrow.IsNew}");
            yield return (Path2D().Fill(brush) with
            {
                PathDataString = "M" + string.Join(" L", arrow.Head.Select(point => Invariant($"{point.X:F1},{point.Y:F1}"))) + " Z",
                StrokeThickness = 0,
            }).IsHitTestVisible(false).WithKey($"head {arrow.From} {arrow.To} {arrow.IsNew}");
        }

        // The line from a variable to the pointer. It starts in the middle of the box, which covers that part of it.
        Element DrawPull(GraphGesture gesture, GraphSelection wanted)
        {
            var end = drawing.Variables.Single(drawn => drawn.Variable.Id == (wanted.From ?? wanted.To));
            return (Path2D().Stroke(Brush(palette.Accent)).StrokeThickness(2).StrokeDashArray(3.5, 2.5) with
            {
                PathDataString = Invariant($"M{end.X:F1},{end.Y:F1} L{gesture.Now.X:F1},{gesture.Now.Y:F1}"),
            }).IsHitTestVisible(false).WithKey("pull");
        }

        IEnumerable<Element> DrawVariable(DrawnVariable drawn)
        {
            var (id, name) = (drawn.Variable.Id, drawn.Variable.Name);
            var isMarked = highlighted == id || (pulled is not null && (pulled.From == id || pulled.To == id));
            var (left, top) = (drawn.X - (GraphDrawing.BoxWidth / 2), drawn.Y - (GraphDrawing.BoxHeight / 2));
            yield return Outline(0, isMarked ? palette.Accent : palette.BoxEdge, isMarked ? 2 : 1, !drawn.Variable.IsMeasured)
                .Fill(Brush(palette.Box)).WithKey($"box {id}");
            if (drawn.IsAdjusted)
            {
                yield return Outline(3, palette.BoxEdge, 1, false).WithKey($"adjusted {id}");
            }

            yield return Button(VStack(0,
                        When(drawn.Role.Length > 0, () => Caption(drawn.Role).Foreground(Brush(palette.QuietText))
                            .HAlign(HorizontalAlignment.Center)),
                        TextBlock(name).Foreground(Brush(palette.Text)).TextTrimming(TextTrimming.CharacterEllipsis).MaxLines(1)
                            .HAlign(HorizontalAlignment.Center)),
                    () => Props.Select(GraphSelection.Variable(id)))
                .SubtleButton().Padding(8, 0).Width(GraphDrawing.BoxWidth).Height(GraphDrawing.BoxHeight).CornerRadius(6)
                .Canvas(left, top).IsHitTestVisible(false).Ref(GetButton(id, null))
                .AutomationName(drawn.Role.Length > 0 ? $"{name}, {drawn.Role.ToLowerInvariant()}" : name)
                .HelpText("Press an arrow key to move it, or Delete to remove it.")
                .OnKeyDown((_, e) => e.Handled = PressKey(id, e.Key)).WithKey($"variable {id}");

            RectangleElement Outline(double inset, Rgba32 color, double thickness, bool isDashed) => Rectangle().Set(outline =>
            {
                (outline.RadiusX, outline.RadiusY) = (6 - inset, 6 - inset);
                (outline.Stroke, outline.StrokeThickness) = (Brush(color), thickness);
                outline.StrokeDashArray = isDashed ? [5 / thickness, 3 / thickness] : [];
            }).Width(GraphDrawing.BoxWidth - (2 * inset)).Height(GraphDrawing.BoxHeight - (2 * inset))
                .Canvas(left + inset, top + inset).IsHitTestVisible(false);
        }

        Element DrawLabel(DrawnArrow arrow)
        {
            var isSelected = selection == GraphSelection.Arrow(arrow.From, arrow.To);
            var text = TextBlock(arrow.Label).FontSize(12)
                .Foreground(Brush(arrow.Kind is ArrowKind.Bias or ArrowKind.Loop ? palette.Problem : palette.Text));
            var (width, height) = (arrow.LabelBounds.Width, arrow.LabelBounds.Height);
            if (arrow.IsNew)
            {
                return Border(text.HAlign(HorizontalAlignment.Center)).Background(Brush(palette.Canvas)).Width(width).Height(height)
                    .Canvas(arrow.LabelBounds.X, arrow.LabelBounds.Y).IsHitTestVisible(false).WithKey("new effect");
            }

            return Button(text, () => Props.Select(GraphSelection.Arrow(arrow.From, arrow.To)))
                .SubtleButton().Background(Brush(palette.Canvas)).Padding(0).Width(width).Height(height).CornerRadius(4)
                .WithBorder(Brush(isSelected ? palette.Accent : palette.Canvas), isSelected ? 2 : 1)
                .Canvas(arrow.LabelBounds.X, arrow.LabelBounds.Y).IsHitTestVisible(false)
                .AutomationName($"{GraphDetails.GetTitle(inputs.Graph, arrow.From, arrow.To)}, {arrow.Label}")
                .Ref(GetButton(arrow.From, arrow.To)).HelpText("Press Delete to remove it.")
                .OnKeyDown((_, e) =>
                {
                    if (e.Key == VirtualKey.Escape && held.Current is not null)
                    {
                        Drop();
                        e.Handled = true;
                    }
                    else if (e.Key == VirtualKey.Delete)
                    {
                        Remove(GraphSelection.Arrow(arrow.From, arrow.To), graph => graph.Remove(arrow.From, arrow.To));
                        e.Handled = true;
                    }
                }).WithKey($"effect {arrow.From} {arrow.To}");
        }

        PointD[] GetHandles()
        {
            if (selection.Part == GraphPart.Arrow && drawing.Arrows.FirstOrDefault(arrow =>
                arrow.From == selection.From && arrow.To == selection.To) is { } arrow)
            {
                return [arrow.Start, arrow.Head[0]];
            }

            return
            [
                .. drawing.Variables.Where(drawn => drawn.Variable.Id == hovered || drawn.Variable.Id == highlighted).SelectMany(drawn => new PointD[]
                {
                    new(drawn.X, drawn.Y - (GraphDrawing.BoxHeight / 2)), new(drawn.X + (GraphDrawing.BoxWidth / 2), drawn.Y),
                    new(drawn.X, drawn.Y + (GraphDrawing.BoxHeight / 2)), new(drawn.X - (GraphDrawing.BoxWidth / 2), drawn.Y),
                }),
            ];
        }

        // The Tab key does not select. If something else stayed selected, it would get the keyboard, and a second Delete would remove it.
        void Remove(GraphSelection part, Func<CausalGraph, CausalGraph> remove)
        {
            Focus(GraphSelection.None, FocusState.Programmatic);
            Props.Select(part);
            Props.Edit(old => old.WithGraph(remove(old.Graph)));
        }

        bool PressKey(int id, VirtualKey key)
        {
            if (key == VirtualKey.Escape && held.Current is not null)
            {
                Drop();
                return true;
            }

            var (right, down) = key switch
            {
                VirtualKey.Left => (-Step, 0),
                VirtualKey.Right => (Step, 0),
                VirtualKey.Up => (0, -Step),
                VirtualKey.Down => (0, Step),
                _ => (0.0, 0.0),
            };
            if (right != 0 || down != 0)
            {
                moved.Current = id;
                Props.Edit(old => old.WithGraph(old.Graph.Move(id, old.Graph[id].X + right, old.Graph[id].Y + down)), $"move {id}");
                return true;
            }

            // After an arrow that the graph cannot have, a person means the arrow and not its cause.
            if (key == VirtualKey.Delete && selection.Part == GraphPart.NewArrow)
            {
                Props.Select(GraphSelection.Variable(id));
                return true;
            }

            if (key == VirtualKey.Delete)
            {
                Remove(GraphSelection.Variable(id), graph => graph.Remove(id));
                return true;
            }

            return false;
        }
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
