// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Plot;

namespace Axiotypic.Bayesian.Plot;

public sealed class TraceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ShiftedChainMarksTheRetainedValueEvenWithoutEnergyOrTermination()
    {
        using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "shifted.json"));
        var fit = ImportedPosterior.FromNetMC(input, PhiloxStreams.Scheme);
        var batch = fit.BeginUpdate();
        batch.Outcome("next", new Normal(2 * batch.Fitted("level") + 1, 1), 1);
        var expected = batch.PredictExpectedResponse(fit, Token).Quantities.Single();

        // A relaxed limit changes the findings, but the recorded divergence still belongs on the figure.
        var trace = fit.Trace(expected, new SamplingCheckOptions(maxRHat: 100, minEssPerChain: 0, maxDivergencesPerChain: 1));
        Assert.Empty(trace.Check.Findings);
        Assert.False(trace.Check.Passed);
        var row = Assert.Single(trace.Rows, item => item.Diverged);
        Assert.Equal((1, 3, 29d), (row.Chain, row.Draw, row.Value));
        Assert.Null(row.Energy);
        Assert.Null(row.Termination);

        var figure = BayesPlots.Trace(trace);
        CheckCoordinates(trace, figure);
        Assert.Single(figure.Panels[0].Layers);
        Assert.Equal(2, figure.Panels[1].Layers.Length);
        var text = Description(figure);
        Assert.Contains("Chain 1 diverged at draw 3, where next[0] was 29.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("warning", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sampling checks did not pass.", text, StringComparison.Ordinal);
        Assert.All(trace.Check.Unavailable, check => Assert.Contains(check.ToString(), text, StringComparison.Ordinal));
    }

    [Fact]
    public void NativeChainsExcludeWarmupAndUseTheSelectedResponseElement()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Outcome("y", new Normal(Functions.Concat(mu, 2 * mu + 1), 1), 2);
        var fit = model.Sample(new NutsOptions(713) { Chains = 2, Warmup = 50, Draws = 20 }, cancellationToken: Token);
        var predictions = model.PredictExpectedResponse(fit, Token);
        var trace = fit.Trace(predictions.Quantities.Single(q => q.Variable.Name == "y" && q.Element == 1));
        Assert.Equal(40, trace.Rows.Count());
        var figure = BayesPlots.Trace(trace);
        CheckCoordinates(trace, figure);
        Assert.DoesNotContain("E-BFMI unavailable", Description(figure), StringComparison.Ordinal);

        var selected = fit.Reweight(_ => 0, cancellationToken: Token).Resample(717, Token);
        Assert.Throws<InvalidOperationException>(() => selected.Trace(selected.Quantities[0]));
    }

    [Fact]
    public void ASingleRetainedDrawHasAVisiblePointAndNoEnergyCheck()
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(717) { Chains = 1, Warmup = 20, Draws = 1 }, cancellationToken: Token);
        var trace = fit.Trace(fit.Quantities.Single());
        var figure = BayesPlots.Trace(trace);
        CheckCoordinates(trace, figure);
        Assert.Contains("E-BFMI unavailable", Description(figure), StringComparison.Ordinal);
    }

    private static void CheckCoordinates(SamplingTrace trace, Figure figure)
    {
        Assert.Equal(trace.Source.Chains, figure.Rows);
        Assert.Equal(1, figure.Columns);
        Assert.Equal(figure, figure.WithSharedX().WithSharedY());
        foreach (var chain in trace.Rows.GroupBy(row => row.Chain))
        {
            var layers = figure.Panels[chain.Key].Layers;
            var x = Column.Copy(chain.Select(row => row.Draw).ToArray());
            var y = Column.Copy(chain.Select(row => row.Value).ToArray());
            var path = chain.Count() == 1 ? Mark.Points(x, y) : Mark.Line(x, y);
            SameData(path.WithKey("trace").WithTitle(trace.Quantity.Name), layers[0]);
            var divergent = chain.Where(row => row.Diverged).ToArray();
            if (divergent.Length == 0)
            {
                Assert.Single(layers);
                continue;
            }

            var points = Mark.Points(Column.Copy(divergent.Select(row => row.Draw).ToArray()),
                Column.Copy(divergent.Select(row => row.Value).ToArray()));
            SameData(points.WithKey("divergences").WithTitle("Divergence"), layers[1]);
        }

        // Layer equality compares both columns. Ignore the palette when checking the data.
        static void SameData(Layer expected, Layer actual)
        {
            var black = new Rgba32(0, 0, 0, 255);
            Assert.Equal(expected.WithColor(black), actual.WithColor(black));
        }
    }

    private static string Description(Figure figure)
    {
        using var output = new MemoryStream();
        figure.WriteSvg(output);
        output.Position = 0;
        var svg = XDocument.Load(output).Root!;
        return svg.Element(svg.Name.Namespace + "desc")!.Value;
    }
}
