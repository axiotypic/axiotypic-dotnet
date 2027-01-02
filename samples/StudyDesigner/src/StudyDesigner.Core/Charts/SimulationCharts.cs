// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic;
using Axiotypic.Plot;
using Axiotypic.Statistics.Distributions;
using StudyDesigner.Core.Kinds;
using StudyDesigner.Core.Simulation;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Charts;

/// <summary>The charts of a study with a Bayesian analysis.</summary>
internal static class SimulationCharts
{
    /// <summary>How often a study claims a gain, by size. A size that has not finished has no dots.</summary>
    public static StudyChart Claims(SimulationState state)
    {
        var inputs = state.Inputs;
        var sizes = inputs.Bayesian.GetSizes();
        var labels = ImmutableArray.CreateBuilder<ChartLabel>();
        labels.Add(ChartLabel.ForLine($"Target {Target(inputs.Target)}", inputs.Target.Target));
        List<(ChartColor Color, List<(double X, SimulatedShare Share)> Points)> series =
        [
            (ChartColor.Muted, Collect(size => size.FalseClaims)),
            (ChartColor.Success, Collect(size => size.Success)),
            (ChartColor.Power, Collect(size => size.Claims)),
        ];
        foreach (var (color, points) in series.AsEnumerable().Reverse())
        {
            // The chances rise with the size, so the line leaves free space above on the left and below on the right.
            ImmutableArray<LabelPlace> places = color switch
            {
                ChartColor.Success => [LabelPlace.BelowRight, LabelPlace.Right, LabelPlace.BelowLeft, LabelPlace.AboveRight],
                ChartColor.Power => [LabelPlace.AboveLeft, LabelPlace.Left, LabelPlace.AboveRight, LabelPlace.BelowRight],
                _ => [LabelPlace.AboveRight, LabelPlace.AboveLeft, LabelPlace.Right],
            };
            labels.AddRange(points.Select(point =>
                new ChartLabel(ShareText.Value(point.Share), ChartLabel.At(point.X, point.Share.Middle), places, 6)));
        }

        if (state.Running is { } running)
        {
            labels.Add(new("Running", ChartLabel.At(sizes.IndexOf(running), 0.5), [LabelPlace.Center]) { IsQuiet = true });
        }

        return new("claims", "Chance of claiming a gain by size",
            $"Each dot is {Count((int)inputs.Bayesian.Studies)} simulated studies. The bars show a 95% interval for the simulation error.",
            palette =>
            {
                List<Layer> layers = [];
                if (state.Running is { } size)
                {
                    double place = sizes.IndexOf(size);
                    layers.Add(Mark.Rectangles([place - 0.35], [place + 0.35], [0.0], [1.0])
                        .WithColor(palette[ChartColor.Muted]).WithOpacity(0.2));
                }

                layers.Add(ChartMarks.Across(inputs.Target.Target));
                foreach (var (color, points) in series.Where(line => line.Points.Count > 0))
                {
                    var x = points.Select(point => point.X).ToArray();
                    if (x.Length > 1)
                    {
                        layers.Add(ChartMarks.Curve(x, points.Select(point => point.Share.Middle), color, palette));
                    }

                    layers.Add(Mark.RangeY(x, points.Select(point => point.Share.Lower).ToArray(),
                        points.Select(point => point.Share.Upper).ToArray(), caps: true).WithColor(palette[color]).WithLineWidth(1.5));
                }

                layers.AddRange(series.SelectMany(line => line.Points.SelectMany(point =>
                    ChartMarks.Marker(point.X, point.Share.Middle, line.Color, palette))));
                var axis = Axis.Linear(new Range<double>(-0.5, sizes.Length - 0.5))
                    .WithTicks([.. sizes.Select((_, i) => (double)i)], [.. sizes.Select(Count)]).WithTitle(inputs.Study.Words.Name);
                return Panel.Create([.. layers]).WithX(axis).WithY(ChartMarks.Chances());
            })
        {
            Legend =
            [
                new($"If the gain is {Entered(inputs.Expected.Gain)}", ChartColor.Power),
                .. inputs.Expected.GainIsUncertain ? [new ChartLegendEntry("Probability of success", ChartColor.Success)] : Array.Empty<ChartLegendEntry>(),
                new("If there is no gain", ChartColor.Muted),
            ],
            Labels = labels.ToImmutable(),
            Markers = [.. series.SelectMany(line => line.Points.Select(point => (point.X, point.Share.Middle)))],
        };

        List<(double, SimulatedShare)> Collect(Func<SimulatedSize, SimulatedShare?> get) =>
            [.. state.Finished.Where(size => get(size) is not null).Select(size => ((double)sizes.IndexOf(size.Size), get(size)!))];
    }

    /// <summary>What the person expects, next to the prior of the analysis. The two are easy to confuse.</summary>
    public static StudyChart Priors(MeansInputs inputs)
    {
        var prior = new NormalDistribution(inputs.Bayesian.PriorMean, inputs.Bayesian.PriorStandardDeviation);
        var beliefs = inputs.Expected.GainIsUncertain ? new NormalDistribution(inputs.Expected.Gain, inputs.Expected.GainStandardDeviation) : null;
        var highest = double.Max(prior.Density(prior.Mean), beliefs?.Density(beliefs.Mean) ?? 0);
        var first = double.Min(Edge(prior, -1), beliefs is null ? 0 : Edge(beliefs, -1));
        var last = double.Max(Edge(prior, 1), beliefs is null ? 1.1 * inputs.Expected.Gain : Edge(beliefs, 1));
        var priorText = $"Analysis prior: mean {Entered(inputs.Bayesian.PriorMean)}, SD {Entered(inputs.Bayesian.PriorStandardDeviation)}";
        return new("priors", "What you expect, and what the analysis assumes",
            (beliefs is null
                ? $"Each simulated study has a true gain of {Points(inputs.Expected.Gain)}, or none."
                : "Each simulated study draws its true gain from the plausible gains.")
            + " The analysis starts from its own prior and never sees the true gain.",
            palette =>
            {
                List<Layer> layers = [.. Curve(prior, ChartColor.Muted)];
                if (beliefs is not null)
                {
                    layers.AddRange(Curve(beliefs, ChartColor.Success));
                }
                else
                {
                    layers.Add(Mark.RuleX(inputs.Expected.Gain).WithColor(palette[ChartColor.Power]).WithLineWidth(2));
                }

                layers.Add(ChartMarks.Upright(0));
                return Panel.Create([.. layers]).WithX(ChartMarks.Amounts(first, last, "Gain (points)"))
                    .WithY(ChartMarks.Densities(highest));

                Layer[] Curve(NormalDistribution curve, ChartColor color)
                {
                    var x = Grid.Between(Edge(curve, -1), Edge(curve, 1), 121).ToArray();
                    var y = x.Select(curve.Density).ToArray();
                    return [ChartMarks.Fill(x, y, color, 0.15, palette), ChartMarks.Curve(x, y, color, palette)];
                }
            })
        {
            Legend =
            [
                beliefs is null
                    ? new($"The gain: {Points(inputs.Expected.Gain)}", ChartColor.Power)
                    : new($"Plausible gains: mean {Entered(inputs.Expected.Gain)}, SD {Entered(inputs.Expected.GainStandardDeviation)}", ChartColor.Success),
                new(priorText, ChartColor.Muted),
            ],
            Labels = [new("No gain", ChartLabel.AtTop(0), [LabelPlace.BelowLeft, LabelPlace.BelowRight], 6)],
        };

        static double Edge(NormalDistribution curve, int side) => curve.Mean + (side * 3.4 * curve.StandardDeviation);
    }
}
