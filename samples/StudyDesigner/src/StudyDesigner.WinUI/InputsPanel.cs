// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core;
using StudyDesigner.Core.Forms;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>
/// The form. The kind of study describes its fields as data, and this draws them, so a new kind needs no change here. A field shows
/// its problem below it, and the results say when one is still missing.
/// </summary>
internal sealed class InputsPanel : Component<InputsPanelProps>
{
    private const double FieldGap = 12;

    public override Element Render()
    {
        var draft = Props.Draft;

        // A form can be empty. The choice of a kind still needs a place, or a person could not go back to another one.
        var form = draft.Inputs.Kind.GetForm(draft.Inputs) is { IsDefaultOrEmpty: false } sections ? sections : [new("The study", [])];
        return VStack(Parts.Gap, [.. form.Select((section, i) => Parts.Section(section.Title,
        [
            .. i == 0 ? [Kinds()] : Array.Empty<Element>(),
            .. section.Items.SelectMany((item, line) => Draw(item, line)),
        ]))]);

        // The kinds differ in their forms, so this choice is not part of any of them.
        Element Kinds() =>
            ComboBox([.. draft.Kinds.Select(kind => kind.Name)], draft.Kinds.IndexOf(draft.Inputs.Kind),
                    i => Props.Update(old => i >= 0 && i < old.Kinds.Length ? old.Choose(old.Kinds[i]) : old))
                .Header("Design").HAlign(Microsoft.UI.Xaml.HorizontalAlignment.Stretch).WithKey("kind");
    }

    // A key keeps a field and its keyboard focus when other fields come or go around it. Each starts with what it is for, so that no
    // name of a field can make two of them the same.
    private IEnumerable<Element> Draw(FormItem item, int line)
    {
        switch (item)
        {
            case FormNote note:
                yield return Parts.Note(note.Text).WithKey($"note {line}");
                break;
            case FormRow row:
                yield return Parts.SideBySide(FieldGap, Parts.Repeat(GridSize.Star(), row.Fields.Length),
                    [.. row.Fields.Select(Draw)]).WithKey($"field {row.Fields[0].Id}");
                break;
            case NumberField { Slider: { } range } field:
                yield return Slide(field, range.First, range.Last).WithKey($"field {field.Id}");
                yield return Problem(field).WithKey($"problem {field.Id}");
                break;
            case FormField field:
                yield return Draw(field).WithKey($"field {field.Id}");
                break;
            default:
                throw new NotSupportedException($"The form cannot show {item.GetType().Name}.");
        }
    }

    // A field is the same element with and without a problem, because another one would lose the keyboard focus.
    private StackElement Draw(FormField field) => field switch
    {
        NumberField { Slider: { } range } number => WithProblem(field, Slide(number, range.First, range.Last)),
        NumberField number => WithProblem(field,
            NumberBox(number.Value, value => Change(number.Change, value), field.Label).NumberFormatter(Parts.WholeNumber)
                .IsEnabled(field.IsEnabled)),
        ListField list => WithProblem(field,
            TextBox(list.Text, text => Change(list.Change, text)).Header(field.Label).IsEnabled(field.IsEnabled)),
        SwitchField box => WithProblem(field,
            CheckBox(box.IsOn, isOn => Change(box.Change, isOn), field.Label).IsEnabled(field.IsEnabled)),
        ChoiceField choice => WithProblem(field, Choose(choice)),
        TableField table => WithProblem(field, Table(table)),
        _ => throw new NotSupportedException($"The form cannot show {field.GetType().Name}."),
    };

    private GridElement Slide(NumberField field, int first, int last) => Parts.SideBySide(FieldGap, [GridSize.Star(), GridSize.Px(96)],
        Slider(double.IsNaN(field.Value) ? first : double.Clamp(field.Value, first, last), first, last,
                value => Change(field.Change, value))
            .Header(field.Label).IsEnabled(field.IsEnabled),
        NumberBox(field.Value, value => Change(field.Change, value)).NumberFormatter(Parts.WholeNumber)
            .AutomationName(field.Label).IsEnabled(field.IsEnabled)
            .VAlign(Microsoft.UI.Xaml.VerticalAlignment.Bottom));

    private Element Choose(ChoiceField field) => field.ShowsAllOptions
        ? RadioButtons([.. field.Options], field.Selected, i => Change(field.Change, i)).AutomationName(field.Label)
            .IsEnabled(field.IsEnabled)
        : ComboBox([.. field.Options], field.Selected, i => Change(field.Change, i)).Header(field.Label)
            .HAlign(Microsoft.UI.Xaml.HorizontalAlignment.Stretch).IsEnabled(field.IsEnabled);

    private StackElement Table(TableField table)
    {
        List<Element> cells = [.. table.Columns.Select((column, i) => Parts.Note(column).Grid(row: 0, column: i + 1))];
        foreach (var (row, (name, values)) in table.Rows.Index())
        {
            cells.Add(TextBlock(name).TextWrapping().VAlign(Microsoft.UI.Xaml.VerticalAlignment.Center).Grid(row: row + 1, column: 0));
            cells.AddRange(values.Select((value, column) =>
                NumberBox(value, entered => Props.Update(old => old.Change(inputs => table.Change(inputs, row, column, entered))))
                    .NumberFormatter(Parts.WholeNumber).AutomationName($"{name}, {table.Columns[column]}").IsEnabled(table.IsEnabled)
                    .Grid(row: row + 1, column: column + 1)));
        }

        return VStack(4, TextBlock(table.Label).TextWrapping(),
            Grid(Parts.Repeat(GridSize.Star(), table.Columns.Length + 1), Parts.Repeat(GridSize.Auto, table.Rows.Length + 1),
                [.. cells]) with
            {
                ColumnSpacing = FieldGap,
                RowSpacing = 4,
            });
    }

    private void Change<T>(Func<StudyInputs, T, StudyInputs> change, T value) =>
        Props.Update(old => old.Change(inputs => change(inputs, value)));

    private static StackElement WithProblem(FormField field, Element control) => VStack(4, control, Problem(field));

    private static Element Problem(FormField field) => field.Problem is { } message
        ? Parts.Note(message).Foreground(Theme.SystemCritical).LiveRegion()
        : Empty();
}
