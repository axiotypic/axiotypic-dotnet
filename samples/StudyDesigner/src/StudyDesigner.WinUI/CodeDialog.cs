// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Controls;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>Shows a program that calculates the numbers of the page with the Axiotypic libraries.</summary>
internal sealed class CodeDialog : Component<CodeDialogProps>
{
    public override Element Render()
    {
        // The dialog fades out after it has closed. It keeps its text until then.
        var shown = UseRef("");
        shown.Current = Props.Code ?? shown.Current;
        var code = shown.Current;
        return (ContentDialog("The same numbers in C#",
            VStack(12,
                TextBlock("Save this as a file such as Study.cs, and run it with \"dotnet run --file Study.cs\". The Axiotypic packages are "
                    + "on their own feed. The README of the repository says how to add it. If you run the app from "
                    + "source, the code may need libraries that are newer than the packages. The README of Study Designer says how to use yours.").TextWrapping(),
                TextBox(code).IsReadOnly().AcceptsReturn().AutomationName("Code").FontFamily("Consolas").Height(420)), "Copy") with
        {
            IsOpen = Props.Code is not null,
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Primary,
            OnClosed = result =>
            {
                if (result == ContentDialogResult.Primary)
                {
                    CopiedText.TryCopy(code);
                }

                Props.Close();
            },
        }).Set(static dialog => dialog.Resources["ContentDialogMaxWidth"] = 960.0);
    }
}
