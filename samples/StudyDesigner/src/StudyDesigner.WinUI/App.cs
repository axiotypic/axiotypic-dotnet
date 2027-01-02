// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core.Kinds;
using StudyDesigner.WinUI.Causal;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>The window: a title bar, the names of the two pages, and the page in front.</summary>
internal sealed class App : Component
{
    private static readonly StudyDraft s_new = new(StudyKinds.All);

    public override Element Render()
    {
        var (shown, show) = UseState(0);
        var (study, updateStudy) = UseReducer(s_new);

        // Both pages stay, so that a person finds each one as they left it.
        return Grid([GridSize.Star()], [GridSize.Auto, GridSize.Auto, GridSize.Star()],
                TitleBar("Study Designer").Tall().Grid(row: 0),
                SelectorBar([SelectorBarItem("Power and assurance"), SelectorBarItem("Causal graph")], shown, show)
                    .AutomationName("Pages").Margin(12, 0).Grid(row: 1),
                ErrorBoundary(Component<PowerPage, PowerPageProps>(new(study, updateStudy)), Failure)
                    .IsVisible(shown == 0).Grid(row: 2),
                ErrorBoundary(Component<CausalGraphPage, CausalGraphPageProps>(new(shown == 1, page =>
                {
                    updateStudy(old => page.CreateStudy(old.GetPart(new ExpectedGain())) is { } handed
                        ? old.Open(handed with { Goals = old.GetPart(handed.Goals) })
                        : old);
                    show(0);
                })), Failure).IsVisible(shown == 1).Grid(row: 2))
            .Backdrop(BackdropKind.Mica);
    }

    // People who try the libraries should see what failed. Reactor hides it in a Release build.
    private static ScrollViewElement Failure(Exception exception) => ScrollView(VStack(Parts.Gap,
        InfoBar("The page stopped because of an error", exception.GetBaseException().Message).Error().IsClosable(false),
        TextBlock(exception.ToString()).TextWrapping().IsTextSelectionEnabled()).Padding(Parts.PagePadding));
}
