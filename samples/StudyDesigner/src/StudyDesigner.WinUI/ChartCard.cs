// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Layout;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using StudyDesigner.Core;
using StudyDesigner.Core.Charts;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>
/// A chart with its title, subtitle and legend. Another thread draws it with Axiotypic.Plot at the size and scale of the
/// screen, so the text is sharp and the window does not wait.
/// </summary>
internal sealed class ChartCard : Component<ChartCardProps>
{
    // Below this width the labels of an axis may not fit.
    private const double SmallestWidth = 300;

    public override Element Render()
    {
        var (chart, palette) = Props;
        var (width, setWidth) = UseState(0.0);
        var (pixels, setPixels) = UseState<ChartPixels?>(null);
        var (error, setError) = UseState<Exception?>(null);
        var drawing = UseRef<LatestWork<ChartRequest, ChartPixels>?>(null);
        var scale = UseDpi() / 96.0;
        if (error is not null)
        {
            throw new InvalidOperationException($"The chart \"{chart.Title}\" could not be drawn.", error);
        }

        UseEffect(() =>
        {
            var work = new LatestWork<ChartRequest, ChartPixels>(ChartPixels.Draw, setPixels, setError);
            drawing.Current = work;
            return work.Dispose;
        });
        var request = new ChartRequest(chart, palette, width, scale);
        UseEffect(() =>
        {
            if (width > 0)
            {
                drawing.Current!.Request(request);
            }
        }, request);
        var bitmap = UseMemo(() => pixels?.ToBitmap(), pixels!);

        return Card(VStack(4,
                BodyStrong(chart.Title).TextWrapping().HeadingLevel(AutomationHeadingLevel.Level2),
                Parts.Note(chart.Subtitle),
                Legend(chart, palette),
                Border(XamlHost(static () => new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left },
                        element =>
                        {
                            var image = (Image)element;
                            image.Source = bitmap;
                            image.Width = pixels is null ? 0 : pixels.Width / pixels.Scale;
                            image.Height = ChartPixels.ChartHeight;
                            AutomationProperties.SetName(image, chart.Title);
                            AutomationProperties.SetFullDescription(image, chart.Description);
                        }))
                    .OnSizeChanged((_, change) => setWidth(double.Max(SmallestWidth, double.Floor(change.NewSize.Width))))
                    .MinWidth(SmallestWidth).Height(ChartPixels.ChartHeight)
                    .Background(Parts.ToBrush(palette.Background)).CornerRadius(4)))
            .Padding(Parts.Gap);
    }

    private static FlexElement Legend(StudyChart chart, ChartPalette palette) => (FlexRow([.. chart.Legend.Select(entry =>
        HStack(6, Parts.Dot(palette[entry.Color]), Caption(entry.Label)))]) with
    {
        Wrap = FlexWrap.Wrap,
        ColumnGap = Parts.Gap,
        RowGap = 4,
    }).Margin(0, 4, 0, 4);
}
