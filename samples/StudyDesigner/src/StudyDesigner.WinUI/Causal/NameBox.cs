// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core.Causal;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI.Causal;

/// <summary>
/// A box for the name of a variable. The graph always has a valid name, so the box keeps what a person types until they leave it.
/// </summary>
internal sealed class NameBox : Component<NameBoxProps>
{
    public override Element Render()
    {
        var (typed, setTyped) = UseState<string?>(null);
        var (graph, variable) = (Props.Graph, Props.Variable);
        var problem = typed is null ? null : graph.GetNameProblem(variable.Id, typed);
        return VStack(4,
            TextBox(typed ?? variable.Name, Type).Header("Name").MaxLength(CausalGraph.LongestName)
                .OnLostFocus((_, _) =>
                {
                    setTyped(null);
                    Props.Finish();
                }),
            problem is null ? Empty() : Parts.Note(problem).Foreground(Theme.SystemCritical).LiveRegion());

        void Type(string text)
        {
            if (text == (typed ?? variable.Name))
            {
                return;
            }

            setTyped(text);
            if (graph.GetNameProblem(variable.Id, text) is null && text.Trim() != variable.Name)
            {
                Props.Rename(text);
            }
        }
    }
}
