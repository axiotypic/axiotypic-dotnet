// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>The window: a title bar and the page.</summary>
internal sealed class App : Component
{
    public override Element Render() => Grid([GridSize.Star()], [GridSize.Auto, GridSize.Star()],
            TitleBar("Study Designer").Tall().Grid(row: 0),
            ErrorBoundary(Component<PowerPage>(), Failure).Grid(row: 1))
        .Backdrop(BackdropKind.Mica);

    // People who try the libraries should see what failed. Reactor hides it in a Release build.
    private static ScrollViewElement Failure(Exception exception) => ScrollView(VStack(Parts.Gap,
        InfoBar("The page stopped because of an error", exception.GetBaseException().Message).Error().IsClosable(false),
        TextBlock(exception.ToString()).TextWrapping().IsTextSelectionEnabled()).Padding(Parts.PagePadding));
}
