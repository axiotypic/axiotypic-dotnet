// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Layout;
using Microsoft.UI.Xaml;
using StudyDesigner.Core.Causal;
using Windows.System;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI.Causal;

/// <summary>The graph with its buttons and the details of what is selected.</summary>
internal sealed class GraphCard : Component<GraphCardProps>
{
    private const double DetailsWidth = 232;

    private static readonly string[] s_openedTypes = [".json", ".txt", ".dag"];
    private static readonly string[] s_savedTypes = [".json"];
    private static readonly string[] s_allTypes = ["*"];

    // Text that is not UTF-8 is not a graph. Without this, a wrong byte would become another character without a word.
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public override Element Render()
    {
        var (history, edit) = (Props.History, Props.Edit);
        var inputs = history.Value;
        var (chosen, select) = UseState(inputs is { Cause: { } cause, Outcome: { } outcome }
            ? GraphSelection.Arrow(cause, outcome)
            : GraphSelection.None);
        var (message, setMessage) = UseState<CausalNotice?>(null);
        var card = UseRef(new ElementRef());
        var graph = UseRef(new ElementRef());
        var selection = chosen.In(inputs.Graph);

        var isWide = Props.Width >= 760;
        var graphWidth = Props.Width - (2 * Parts.Gap) - (isWide ? DetailsWidth + Parts.Gap : 0);
        var editor = Component<GraphEditor, GraphEditorProps>(
            new(inputs, Props.Analysis, Props.Palette, graphWidth, selection, select, edit, card.Current, graph.Current));
        var details = Component<GraphDetailsPanel, GraphDetailsPanelProps>(
            new(inputs.Graph, selection, select, edit, () => Props.Update(old => old.Finish()),
                action => Props.Update(old => old.Cancel(action)),
                () => graph.Current.Current?.Focus(FocusState.Programmatic)));
        return Card(VStack(12,
            FlexRow(
                BodyStrong("What affects what").HeadingLevel(Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2)
                    .VAlign(VerticalAlignment.Center).Flex(grow: 1),
                Button("Add variable", AddVariable).SubtleButton().IsEnabled(inputs.Graph.HasSpace),
                Button("Add arrow", () => select(GraphSelection.NewArrow(
                        selection.Part == GraphPart.Variable ? selection.From : null, null)))
                    .SubtleButton().IsEnabled(inputs.Graph.Variables.Length > 1),
                Command("Undo", history.CanUndo, () => Props.Update(old => old.Undo()), VirtualKey.Z),
                Command("Redo", history.CanRedo, () => Props.Update(old => old.Redo()), VirtualKey.Y),
                Button("Arrange", () => edit(old => old.WithGraph(old.Graph.Arrange()))).SubtleButton(),
                Command("Open", true, Open, VirtualKey.O),
                Command("Save", true, Save, VirtualKey.S)) with
            {
                Wrap = FlexWrap.Wrap,
            },
            message is null ? Empty() : Message(message, () => setMessage(null)),
            Parts.Split(isWide, [GridSize.Star(), GridSize.Px(DetailsWidth)], editor, details))).Padding(Parts.Gap).Ref(card.Current);

        // The shortcut of a button works on the whole page. A command host would take it only from inside the card, but a person can
        // also undo what they chose in the form.
        ButtonElement Command(string label, bool canExecute, Action execute, VirtualKey key) => Button(new Command
        {
            Label = label,
            Execute = execute,
            CanExecute = canExecute && Props.IsActive,
            Accelerator = Accelerator(key, VirtualKeyModifiers.Control),
        }).SubtleButton();

        void AddVariable()
        {
            var (changed, added) = inputs.Graph.AddVariable();
            edit(old => old.WithGraph(changed));
            select(GraphSelection.Variable(added.Id));
        }

        async void Open()
        {
            try
            {
                var file = await PickFileAsync(new FilePickerOptions
                {
                    Title = "Open a graph",
                    FileTypeChoices = new FileTypeChoice[] { new("Graphs", s_openedTypes), new("All files", s_allTypes) },
                }).ConfigureAwait(true);
                if (file is null)
                {
                    return;
                }

                if (new FileInfo(file.Path).Length > GraphFile.LargestFile)
                {
                    throw new InvalidDataException("The file is too large for a graph.");
                }

                var (opened, note) = GraphFile.Read(await File.ReadAllTextAsync(file.Path, s_utf8).ConfigureAwait(true));
                edit(_ => opened);
                select(GraphSelection.None);
                setMessage(note is null ? null : new(NoticeLevel.Information, "The effects are not in the file", note));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException)
            {
                setMessage(new(NoticeLevel.Problem, "The graph did not open",
                    error is DecoderFallbackException ? "The file is not text." : error.Message));
            }
        }

        async void Save()
        {
            try
            {
                var file = await PickSaveFileAsync(new SaveFilePickerOptions(new FileTypeChoice[] { new("Study Designer graph", s_savedTypes) }, "causal-graph")
                {
                    Title = "Save the graph",
                }).ConfigureAwait(true);
                if (file is not null)
                {
                    await File.WriteAllTextAsync(file.Path, GraphFile.Write(inputs), s_utf8).ConfigureAwait(true);
                    setMessage(null);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                setMessage(new(NoticeLevel.Problem, "The graph was not saved", error.Message));
            }
        }
    }

    private static InfoBarElement Message(CausalNotice message, Action close)
    {
        var bar = InfoBar(message.Title, message.Message).Closed(close);
        return (message.Level == NoticeLevel.Problem ? bar.Error() : bar.Informational()).WithKey(message.Title + message.Message);
    }
}
