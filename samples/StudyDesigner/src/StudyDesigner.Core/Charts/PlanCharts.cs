// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Plot;
using Axiotypic.Statistics.Distributions;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Charts;

/// <summary>The charts of a study with a t test.</summary>
internal static class PlanCharts
{
    // How far the curve of an estimate goes from its center, in standard errors. Its height there is too small to see.
    private const double Reach = 3.7;

    public static ImmutableArray<StudyChart> Create(StudyPlan plan) => plan.ProbabilityOfSuccess is { } success
        ? [Estimates(plan), Sizes(plan), Found(plan, success), Differences(plan)]
        : [Estimates(plan), Sizes(plan), Differences(plan)];

    private static StudyChart Estimates(StudyPlan plan)
    {
        var (gain, limit) = (plan.Inputs.Gain, plan.CriticalEstimate);
        var (nothing, expected) = (Curve(0), Curve(gain));
        var twoSided = plan.Inputs.Claim == StudyClaim.GainOrLoss;
        var highest = expected.Density(gain);
        var reach = Reach * plan.Planned.StandardError;
        var first = twoSided ? double.Min(-reach, -1.1 * limit) : -reach;
        var last = double.Max(gain + reach, 1.1 * limit);

        var labels = ImmutableArray.CreateBuilder<ChartLabel>();
        labels.Add(new($"Counts as a gain: above {Rounded(limit)}", ChartLabel.AtTop(limit),
            [LabelPlace.BelowRight, LabelPlace.BelowLeft]));
        if (limit < gain + reach)
        {
            labels.Add(ShareLabel(plan.Planned.Power, expected, limit, gain + reach));
        }

        var size = Size(plan.Inputs.Design, plan.Inputs.PlannedSize);
        var counts = twoSided
            ? $"above about {Rounded(limit)} points counts as a gain, and one below {Rounded(-limit)} as a loss"
            : $"above about {Rounded(limit)} points counts as a gain";
        return new("estimates", "What one study might estimate",
            $"With {size}, an estimate {counts}. {(twoSided ? "One of the two" : "That")} happens in {Percent(plan.Planned.Power)} of " +
            $"studies if the gain is {Entered(gain)}, and in {Percent(plan.Inputs.Level)} if there is none.",
            palette =>
            {
                List<Layer> layers = [];
                Shade(nothing, limit, reach, ChartColor.Muted, 0.6);
                if (twoSided)
                {
                    Shade(nothing, -reach, -limit, ChartColor.Muted, 0.6);
                    Shade(expected, gain - reach, -limit, ChartColor.Power, 0.22);
                    layers.Add(ChartMarks.Limit(-limit));
                }

                Shade(expected, limit, gain + reach, ChartColor.Power, 0.22);
                layers.Add(ChartMarks.Limit(limit));
                layers.Add(Line(nothing, 0, ChartColor.Muted));
                layers.Add(Line(expected, gain, ChartColor.Power));
                return Panel.Create([.. layers]).WithX(ChartMarks.Amounts(first, last, "Estimated gain (points)"))
                    .WithY(ChartMarks.Densities(highest));

                void Shade(NormalDistribution curve, double from, double to, ChartColor color, double opacity)
                {
                    if (from < to)
                    {
                        var x = Grid.Between(from, to, 61).ToArray();
                        layers.Add(ChartMarks.Fill(x, x.Select(curve.Density), color, opacity, palette));
                    }
                }

                Layer Line(NormalDistribution curve, double center, ChartColor color)
                {
                    var x = Grid.Between(center - reach, center + reach, 121).ToArray();
                    return ChartMarks.Curve(x, x.Select(curve.Density), color, palette);
                }
            })
        {
            Legend =
            [
                new("If there is no gain", ChartColor.Muted),
                new($"If the gain is {Points(gain)}", ChartColor.Power),
            ],
            Labels = labels.ToImmutable(),
        };

        NormalDistribution Curve(double center) => new(center, plan.Planned.StandardError);
    }

    private static StudyChart Sizes(StudyPlan plan)
    {
        var inputs = plan.Inputs;
        var (size, target) = (inputs.PlannedSize, inputs.Target);
        var largest = NiceNumber.AtLeast(plan.BySize[^1].Size);
        List<(double X, double Y, ChartColor Color)> markers = [(size, plan.Planned.Power, ChartColor.Power)];
        var labels = ImmutableArray.CreateBuilder<ChartLabel>();
        var power = plan.Planned.Power;
        var isUncertain = plan.ProbabilityOfSuccess is not null;
        labels.Add(ChartLabel.ForLine($"Target {Target(inputs)}", target));
        labels.Add(new(Percent(power), ChartLabel.At(size, power),
            plan.ProbabilityOfSuccess > power
                ? [LabelPlace.BelowRight, LabelPlace.Right, LabelPlace.Below]
                : [LabelPlace.AboveLeft, LabelPlace.Above, LabelPlace.Right, LabelPlace.BelowRight], ChartLabel.MarkerGap - 3));
        if (plan.ProbabilityOfSuccess is { } success)
        {
            markers.Add((size, success, ChartColor.Success));
            labels.Add(new(Percent(success), ChartLabel.At(size, success),
                success > power
                    ? [LabelPlace.AboveLeft, LabelPlace.Above, LabelPlace.Right]
                    : [LabelPlace.BelowRight, LabelPlace.Right, LabelPlace.BelowLeft], ChartLabel.MarkerGap - 3));
        }

        // It has only two places, so it chooses first.
        labels.Insert(0, new($"Planned: {Count(size)}", ChartLabel.At(size, 0), [LabelPlace.AboveRight, LabelPlace.AboveLeft], 6));
        var needed = isUncertain ? plan.SizeForSuccess?.Size : plan.SizeForPower.Size;
        if (needed is { } enough && enough <= largest && enough != size)
        {
            var color = isUncertain ? ChartColor.Success : ChartColor.Power;
            var chance = isUncertain ? plan.SizeForSuccess!.Value.Probability : plan.SizeForPower.Probability;
            markers.Add((enough, chance, color));
            labels.Add(new(Size(inputs.Design, enough), ChartLabel.At(enough, chance),
                [LabelPlace.Below, LabelPlace.BelowLeft, LabelPlace.BelowRight, LabelPlace.Above], ChartLabel.MarkerGap));
        }

        var ceiling = plan.SizeForSuccess?.Ceiling;
        if (ceiling is { } highest)
        {
            labels.Add(ChartLabel.ForLine($"Highest possible {Percent(highest)}", highest));
        }

        return new("sizes", isUncertain ? "Chance of success by size" : "Power by size", SizesSubtitle(plan),
            palette =>
            {
                List<Layer> layers = [ChartMarks.Across(target)];
                if (ceiling is { } limit)
                {
                    layers.Add(ChartMarks.Across(limit));
                }

                var sizes = plan.BySize.Select(point => (double)point.Size).ToArray();
                layers.Add(ChartMarks.Stem(size, double.Max(power, plan.ProbabilityOfSuccess ?? 0), palette));
                layers.Add(ChartMarks.Curve(sizes, plan.BySize.Select(point => point.Power), ChartColor.Power, palette));
                if (isUncertain)
                {
                    layers.Add(ChartMarks.Curve(
                        sizes, plan.BySize.Select(point => point.Success!.Value), ChartColor.Success, palette));
                }

                layers.AddRange(markers.SelectMany(marker => ChartMarks.Marker(marker.X, marker.Y, marker.Color, palette)));
                return Panel.Create([.. layers]).WithX(ChartMarks.Amounts(0, largest, SizeName(inputs.Design)))
                    .WithY(ChartMarks.Chances());
            })
        {
            Legend = isUncertain
                ?
                [
                    new($"Power, if the gain is {Entered(inputs.Gain)}", ChartColor.Power),
                    new("Probability of success", ChartColor.Success),
                ]
                : [new($"Power, if the gain is {Entered(inputs.Gain)}", ChartColor.Power)],
            Labels = labels.ToImmutable(),
            Markers = [.. markers.Select(marker => (marker.X, marker.Y))],
        };
    }

    private static string SizesSubtitle(StudyPlan plan)
    {
        var inputs = plan.Inputs;
        var target = Target(inputs);
        var forPower = plan.SizeForPower.Size is { } size
            ? $"If the gain is exactly {Entered(inputs.Gain)}, {Size(inputs.Design, size)} {(inputs.Design == StudyDesign.TwoGroups ? "is" : "are")} enough for {target}."
            : $"If the gain is exactly {Entered(inputs.Gain)}, no size up to {Count(plan.SizeForPower.LargestSize)} reaches {target}.";
        return plan.SizeForSuccess switch
        {
            null => forPower,
            { Size: { } needed } => $"{forPower} Allowing for the uncertainty in the gain, it takes {Count(needed)}.",
            _ => $"{forPower} Allowing for the uncertainty in the gain, no size is enough.",
        };
    }

    private static StudyChart Found(StudyPlan plan, double success)
    {
        var gains = plan.PlausibleGains;
        var highest = gains.Max(point => point.Density);
        var x = gains.Select(point => point.Gain).ToArray();
        var labels = ImmutableArray.CreateBuilder<ChartLabel>();
        if (gains[0].Gain < 0)
        {
            labels.Add(new($"{Percent(plan.ShareBelowZero)} below 0", ChartLabel.AtTop(0),
                [LabelPlace.BelowLeft, LabelPlace.BelowRight], 6));
        }

        // The middle of the part that is found.
        var total = gains.Sum(point => point.Found);
        var center = total > 0 ? gains.Sum(point => point.Gain * point.Found) / total : 0;
        var nearest = gains.MinBy(point => double.Abs(point.Gain - center));
        if (nearest.Found > 0.2 * highest)
        {
            labels.Add(new(Percent(success), ChartLabel.At(center, nearest.Found / 3), [LabelPlace.Center]));
        }

        return new("found", "Which plausible gains the study would find",
            $"All the gains you think plausible, split by whether a study with {Size(plan.Inputs.Design, plan.Inputs.PlannedSize)} " +
            $"would find them. It finds {Percent(success)} overall and tends to miss the small ones.",
            palette =>
            {
                List<Layer> layers =
                [
                    Mark.Band(x, gains.Select(point => point.Found).ToArray(), gains.Select(point => point.Density).ToArray())
                        .WithColor(palette[ChartColor.Muted]).WithOpacity(0.27),
                    ChartMarks.Fill(x, gains.Select(point => point.Found), ChartColor.Success, 0.4, palette),
                ];
                if (gains[0].Gain < 0)
                {
                    layers.Add(ChartMarks.Upright(0));
                }

                layers.Add(ChartMarks.Curve(x, gains.Select(point => point.Density), ChartColor.Muted, palette));
                layers.Add(ChartMarks.Curve(x, gains.Select(point => point.Found), ChartColor.Success, palette));
                return Panel.Create([.. layers]).WithX(ChartMarks.Amounts(x[0], x[^1], "True gain (points)"))
                    .WithY(ChartMarks.Densities(highest));
            })
        {
            Legend = [new("Found", ChartColor.Success), new("Missed", ChartColor.Muted)],
            Labels = labels.ToImmutable(),
        };
    }

    private static StudyChart Differences(StudyPlan plan)
    {
        var inputs = plan.Inputs;
        var x = plan.ByGain.Select(point => point.Gain).ToArray();
        var (power, less) = (plan.Planned.Power, plan.PowerWithLargerSpread);
        var spread = Entered(inputs.StandardDeviation);
        var (smaller, larger) = (Rounded(plan.SmallerSpread), Rounded(plan.LargerSpread));
        var above = Reaches(point => point.SmallerSpread, 0.6);
        var below = Reaches(point => point.LargerSpread, 0.35);
        return new("differences", "If the gain or the spread is different",
            $"Power with {Size(inputs.Design, inputs.PlannedSize)}. If the standard deviation is {larger} and not {spread}, power " +
            $"for a gain of {Entered(inputs.Gain)} falls from {Percent(power)} to {Percent(less)}.",
            palette => Panel.Create(
                [
                    ChartMarks.Across(inputs.Target),
                    ChartMarks.Curve(x, plan.ByGain.Select(point => point.SmallerSpread), ChartColor.Muted, palette),
                    ChartMarks.Curve(x, plan.ByGain.Select(point => point.LargerSpread), ChartColor.Muted, palette),
                    ChartMarks.Curve(x, plan.ByGain.Select(point => point.AsPlanned), ChartColor.Power, palette),
                    .. ChartMarks.Marker(inputs.Gain, less, ChartColor.Muted, palette),
                    .. ChartMarks.Marker(inputs.Gain, power, ChartColor.Power, palette),
                ])
                .WithX(ChartMarks.Amounts(0, x[^1], "True gain (points)")).WithY(ChartMarks.Chances()))
        {
            Legend =
            [
                new($"SD {spread}, as planned", ChartColor.Power),
                new($"SD {smaller} and SD {larger}", ChartColor.Muted),
            ],
            Labels =
            [
                ChartLabel.ForLine($"Target {Target(inputs)}", inputs.Target),
                new(Percent(less), ChartLabel.At(inputs.Gain, less),
                    [LabelPlace.BelowRight, LabelPlace.Right, LabelPlace.Below], ChartLabel.MarkerGap - 3),
                new($"SD {smaller}", ChartLabel.At(above.Gain, above.SmallerSpread), [LabelPlace.Left, LabelPlace.AboveLeft], 8),
                new($"SD {larger}", ChartLabel.At(below.Gain, below.LargerSpread), [LabelPlace.BelowRight, LabelPlace.Right], 5),
            ],
            Markers = [(inputs.Gain, power), (inputs.Gain, less)],
        };

        GainPoint Reaches(Func<GainPoint, double> value, double height) =>
            plan.ByGain.FirstOrDefault(point => value(point) >= height, plan.ByGain[^1]);
    }

    // Puts a share in the middle of its shaded part, a third of the way up.
    private static ChartLabel ShareLabel(double share, NormalDistribution curve, double from, double to)
    {
        var middle = curve.Quantile((curve.CumulativeProbability(from) + 1) / 2);
        var center = double.Clamp(middle, from, to);
        return new(Percent(share), ChartLabel.At(center, curve.Density(center) / 3), [LabelPlace.Center, LabelPlace.Right]);
    }
}
