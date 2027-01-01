// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core.Causal;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI.Causal;

/// <summary>
/// A box for the name of a variable. The graph follows each valid name, and the box keeps what a person types until they leave it. If
/// the name is not valid then, the variable gets back the name from before the typing, and not the last part that was valid.
/// </summary>
internal sealed class NameBox : Component<NameBoxProps>
{
    public override Element Render()
    {
        var (typed, setTyped) = UseState<string?>(null);

        // A person can leave the box before the last letter is on the screen, so the handler does not use the state.
        var isRefused = UseRef(false);
        var (graph, variable) = (Props.Graph, Props.Variable);
        var problem = typed is null ? null : graph.GetNameProblem(variable.Id, typed);
        return VStack(4,
            TextBox(typed ?? variable.Name, Type).Header("Name").MaxLength(CausalGraph.LongestName)
                .OnLostFocus((_, _) =>
                {
                    setTyped(null);
                    (isRefused.Current ? Props.Cancel : Props.Finish)();
                    isRefused.Current = false;
                }),
            problem is null ? Empty() : Parts.Note(problem).Foreground(Theme.SystemCritical).LiveRegion());

        void Type(string text)
        {
            if (text == (typed ?? variable.Name))
            {
                return;
            }

            setTyped(text);
            isRefused.Current = graph.GetNameProblem(variable.Id, text) is not null;
            if (!isRefused.Current && text.Trim() != variable.Name)
            {
                Props.Rename(text);
            }
        }
    }
}
