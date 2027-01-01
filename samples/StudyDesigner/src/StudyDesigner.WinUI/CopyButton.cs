// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using StudyDesigner.Core.Pages;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>A button that copies the report and then says for a moment that it did.</summary>
internal sealed class CopyButton : Component<CopyButtonProps>
{
    public override Element Render()
    {
        var (answer, setAnswer) = UseState<string?>(null);
        UseEffect(() =>
        {
            var source = new CancellationTokenSource();
            if (answer is not null)
            {
                _ = Task.Delay(TimeSpan.FromSeconds(3), source.Token)
                    .ContinueWith(_ => setAnswer(null), source.Token, TaskContinuationOptions.NotOnCanceled, TaskScheduler.Default);
            }

            return () =>
            {
                source.Cancel();
                source.Dispose();
            };
        }, answer!);

        return Button(answer ?? Props.Label, () => setAnswer(
                CopiedText.TryCopy(StudyReport.ToMarkdown(Props.Page!), StudyReport.ToHtml(Props.Page!)) ? "Copied" : "Try again"))
            .IsEnabled(Props.Page is not null).LiveRegion();
    }
}
