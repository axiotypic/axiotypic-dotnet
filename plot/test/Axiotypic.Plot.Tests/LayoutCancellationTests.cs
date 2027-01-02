// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Testing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class LayoutCancellationTests
{
    private const int Stride = 320 * 4;
    private static readonly SizeD _size = new(320, 240);
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);
    private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

    [Fact]
    public void CancellationIsDistinctFromAPageThatCannotFit()
    {
        var prepared = Figure.Single(Plots.Line([0, 1], [1, 2])).Prepare(TestContext.Current.CancellationToken);
        var tiny = new SizeD(10, 10);
        Assert.False(prepared.TryLayout(tiny, _style, _culture, TestContext.Current.CancellationToken, out var layout, out var faults));
        Assert.Null(layout);
        Assert.NotEmpty(faults);

        var token = new CancellationToken(true);
        var error = Assert.Throws<OperationCanceledException>(() => prepared.Layout(_size, _style, _culture, token));
        Assert.Equal(token, error.CancellationToken);
        error = Assert.Throws<OperationCanceledException>(() => prepared.TryLayout(tiny, _style, _culture, token, out _, out _));
        Assert.Equal(token, error.CancellationToken);
        error = Assert.Throws<OperationCanceledException>(() => prepared.Layout(token));
        Assert.Equal(token, error.CancellationToken);
    }

    [Fact]
    public void AFigureStopsDuringLayoutWithTheTokenOfTheCaller()
    {
        using var source = new CancellationTokenSource();

        // Only layout reads the font, so preparation has finished when this cancels.
        var style = new TextStyle(ObservedFont.Load(source.Cancel), 12);
        var figure = Figure.Single(Plots.Line([0, 1], [1, 2]));
        var error = Assert.Throws<OperationCanceledException>(() => figure.Layout(_size, style, _culture, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Single(figure.Layout(_size, style, _culture, TestContext.Current.CancellationToken).Panels);
    }

    [Theory]
    [InlineData(2)] // Check the projected positions.
    [InlineData(4)] // Sort the unordered positions.
    [InlineData(6)] // Draw the points.
    public void CancellationStopsTheCurrentLayer(int stopAt)
    {
        using var source = new CancellationTokenSource();
        var reads = 0;
        var prepared = ObserveReads(() =>
        {
            if (++reads == stopAt)
            {
                source.Cancel();
            }
        });

        var error = Assert.Throws<OperationCanceledException>(() => prepared.TryLayout(_size, _style, _culture, source.Token, out _, out _));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(stopAt, reads);

        // The prepared data remains usable, including after a stop with a rented projection buffer.
        var layout = prepared.Layout(_size, _style, _culture, TestContext.Current.CancellationToken);
        Assert.Single(layout.Panels);
    }

    [Fact]
    public void AStopBetweenLabelsReachesEachPanelAndItsCachedMeasurements()
    {
        using var source = new CancellationTokenSource();
        var text = new LabelMeasurer(_style, _culture, source.Token);
        var panel = text.ForPanel();
        Assert.True(text.Measure("First") > 0);
        Assert.True(panel.Measure("First") > 0);
        source.Cancel();

        Assert.Equal(source.Token, Assert.Throws<OperationCanceledException>(() => text.Measure("Next")).CancellationToken);
        Assert.Equal(source.Token, Assert.Throws<OperationCanceledException>(() => panel.Measure("Next")).CancellationToken);
        Assert.Equal(source.Token, Assert.Throws<OperationCanceledException>(() => panel.Measure("First")).CancellationToken);
    }

    [Fact]
    public void AStopWithinALabelLeavesNoMeasurement()
    {
        using var source = new CancellationTokenSource();
        var style = new TextStyle(ObservedFont.Load(source.Cancel), 12);
        var text = new LabelMeasurer(style, _culture, source.Token);

        // Nothing has canceled the token when the measurer checks it, just before it sets the label.
        var error = Assert.Throws<OperationCanceledException>(() => text.Measure("First"));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(0, text.Ascent);
        Assert.Equal(0, text.Descent);

        // The style keeps no trace of the stop.
        var again = new LabelMeasurer(style, _culture, TestContext.Current.CancellationToken);
        var expected = new LabelMeasurer(_style, _culture, TestContext.Current.CancellationToken);
        Assert.Equal(expected.Measure("First"), again.Measure("First"));
        Assert.Equal(expected.Ascent, again.Ascent);
        Assert.Equal(expected.Descent, again.Descent);
    }

    [Fact]
    public void AStopWithinALabelReachesTheCallerOfTryLayout()
    {
        using var source = new CancellationTokenSource();

        // The selector makes layout look for the character in the next font, after the first one has canceled the token.
        var readsFallback = false;
        var style = new TextStyle(ObservedFont.Load(source.Cancel), 12)
        {
            FallbackFaces = [ObservedFont.Load(() => readsFallback = true)],
        };
        var prepared = Figure.Single(Plots.Line([0, 1], [1, 2])).WithTitle("A\uFE0F").Prepare(TestContext.Current.CancellationToken);

        var error = Assert.Throws<OperationCanceledException>(
            () => prepared.TryLayout(_size, style, _culture, source.Token, out _, out _));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.False(readsFallback, "Layout went on with the label after the stop.");

        var expected = prepared.Layout(_size, _style, _culture, TestContext.Current.CancellationToken);
        var again = prepared.Layout(_size, style, _culture, TestContext.Current.CancellationToken);
        Assert.True(readsFallback);
        Assert.Equal<PlacedLabel>(expected.Labels, again.Labels);
    }

    [Fact]
    public void AReaderFailureIsPreservedEvenIfCancellationArrives()
    {
        using var source = new CancellationTokenSource();
        var failure = new InvalidOperationException();
        var prepared = ObserveReads(() =>
        {
            source.Cancel();
            throw failure;
        });

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => prepared.Layout(_size, _style, _culture, source.Token)));
    }

    [Fact]
    public void ObservationPreservesTheGridLabelsWarningsAndPixels()
    {
        var points = Plots.Points([0, 10, double.Epsilon], [2, 0, 1]);
        var prepared = Figure.Grid(1, 2, points, Plots.Line([0, 10], [1, 3])).WithSharedX().Prepare(TestContext.Current.CancellationToken);
        var expected = prepared.Layout(_size, _style, _culture, CancellationToken.None);
        using var source = new CancellationTokenSource();
        Assert.True(prepared.TryLayout(_size, _style, _culture, source.Token, out var actual, out var diagnostics));
        Assert.Equal<PlacedLabel>(expected.Labels, actual.Labels);
        Assert.Equal(expected.Panels.Select(p => (p.Key, p.Bounds, p.PlotArea)), actual.Panels.Select(p => (p.Key, p.Bounds, p.PlotArea)));
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, Assert.Single(diagnostics).Code);
        Assert.Equal(expected.Diagnostics.Select(Warning), diagnostics.Select(Warning));

        var plain = new byte[Stride * 240];
        var observed = new byte[plain.Length];
        Rasterizer.RenderInto(expected.Picture, plain, Stride, cancellationToken: CancellationToken.None);
        Rasterizer.RenderInto(actual.Picture, observed, Stride, cancellationToken: source.Token);
        Assert.Equal(plain, observed);

        static object Warning(PlotDiagnostic d) => (d.Code, d.Message, d.Panel, d.Layer, d.Channel, d.Row);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReplacedRequestCannotDisplayEvenIfItsPixelsWereReady(bool pixelsReady)
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var current = 1;
        var old = new byte[Stride * 240];
        var latest = new byte[old.Length];
        var displayed = new List<byte[]>();
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Hold the old request just before rasterization or just before display, with no clock or scheduler race.
        var earlier = DrawAsync(current, Plots.Line([0, 1], [0, 1]), old, first.Token);
        Assert.False(earlier.IsCompleted);
        current++;
        await first.CancelAsync().ConfigureAwait(true);
        var replacement = Plots.Line([0, 1], [1, 0]);
        await DrawAsync(current, replacement, latest, second.Token).ConfigureAwait(true);
        Assert.Same(latest, Assert.Single(displayed));
        resume.SetResult();

        if (pixelsReady)
        {
            await earlier.ConfigureAwait(true);
            Assert.NotEqual(latest, old);
        }
        else
        {
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => earlier).ConfigureAwait(true);
            Assert.Equal(first.Token, error.CancellationToken);
        }

        Assert.Same(latest, Assert.Single(displayed));
        // Only after the earlier task has ended can its entire buffer be reused.
        var picture = Figure.Single(replacement).Prepare(TestContext.Current.CancellationToken).Layout(_size, _style, _culture, second.Token).Picture;
        Rasterizer.RenderInto(picture, old, Stride, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(latest, old);

        async Task DrawAsync(int request, Panel panel, byte[] pixels, CancellationToken token)
        {
            var layout = Figure.Single(panel).Prepare(token).Layout(_size, _style, _culture, token);
            if (request == 1 && !pixelsReady)
            {
                await resume.Task.ConfigureAwait(true);
            }

            Rasterizer.RenderInto(layout.Picture, pixels, Stride, cancellationToken: token);
            if (request == 1 && pixelsReady)
            {
                await resume.Task.ConfigureAwait(true);
            }

            if (request == current)
            {
                displayed.Add(pixels);
            }
        }
    }

    private static PreparedFigure ObserveReads(Action onRead)
    {
        var prepared = Figure.Single(Plots.Points([2, 1, 3, 4], [3, 2, 4, 1])).Prepare();
        var panel = prepared.Panels[0];
        var layer = panel.Layers[0];
        var columns = layer.Channels.SetItem(0, new ObservedColumn(layer.Channels[0], onRead));
        var observed = panel with { Layers = [layer with { Channels = columns }] };
        return new(null, [observed], prepared.Shape, null, prepared.Style);
    }

    private sealed record ObservedColumn(PreparedColumn Inner, Action OnRead) : PreparedColumn(Inner.Name)
    {
        public override Type ValueType => Inner.ValueType;

        public override bool IsNumeric => Inner.IsNumeric;

        public override int Length => Inner.Length;

        public override object Display(int row) => throw new NotSupportedException();

        public override ExactNumber ReadExact(int row) => Inner.ReadExact(row);

        public override ShortNumber ReadShort(int row)
        {
            OnRead();
            return Inner.ReadShort(row);
        }
    }
}
