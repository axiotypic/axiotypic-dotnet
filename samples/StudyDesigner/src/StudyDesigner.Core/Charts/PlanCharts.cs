// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Plot;
using Axiotypic.Statistics;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Charts;

/// <summary>The charts of a study with a t test.</summary>
internal static class PlanCharts
{
    public static ImmutableArray<StudyChart> Create(StudyPlan plan)
    {
        var charts = ImmutableArray.CreateBuilder<StudyChart>();
        charts.Add(Estimates(plan));
        charts.Add(Sizes(plan));
        if (plan.ProbabilityOfSuccess is { } success)
        {
            charts.Add(Found(plan, success));
        }

        charts.Add(Differences(plan));
        if (plan is { ProbabilityOfNarrowInterval: { } narrow, SizeForNarrowInterval: { } needed })
        {
            charts.Add(Precision(plan, narrow, needed));
        }

        return charts.ToImmutable();
    }

    private static StudyChart Estimates(StudyPlan plan)
    {
        var (gain, limit) = (plan.Study.Expected.Gain, plan.CriticalEstimate);
        var (nothing, expected) = (new EstimateCurve(plan, 0), new EstimateCurve(plan, gain));
        var twoSided = plan.Study.TTest.Claim == StudyClaim.GainOrLoss;
        var first = double.Min(double.Min(nothing.First, expected.First), twoSided ? -1.1 * limit : 0);
        var last = double.Max(double.Max(nothing.Last, expected.Last), 1.1 * limit);

        var labels = ImmutableArray.CreateBuilder<ChartLabel>();
        labels.Add(new($"Counts as a gain: above {Rounded(limit)}", ChartLabel.AtTop(limit),
            [LabelPlace.BelowRight, LabelPlace.BelowLeft]));
        if (limit < expected.Last)
        {
            // In the middle of the shaded part, a third of the way up. If that part is too low for text, above it.
            var center = double.Clamp(expected.GetMiddleAbove(limit), limit, expected.Last);
            var height = expected.GetHeight(center);
            var (at, places) = height > 0.2 * expected.Highest
                ? (height / 3, ImmutableArray.Create(LabelPlace.Center, LabelPlace.Right))
                : (height, [LabelPlace.AboveRight, LabelPlace.Above]);
            labels.Add(new(Percent(expected.GetShareAbove(limit)), ChartLabel.At(center, at), places));
        }

        var size = plan.Study.Words.Describe(plan.Study.TTest.PlannedSize);
        var counts = twoSided
            ? $"With {size}, an estimate above {Rounded(limit)} points counts as a gain, and one below {Rounded(-limit)} as a loss. " +
                $"If the gain is {Entered(gain)}, {Percent(expected.GetShareAbove(limit))} of studies find a gain and " +
                $"{Percent(expected.GetShareBelow(-limit))} a loss. If there is none, {Percent(plan.Study.TTest.Level)} find one or the other."
            : $"With {size}, an estimate above {Rounded(limit)} points counts as a gain. That happens in " +
                $"{Percent(plan.Planned.Power)} of studies if the gain is {Entered(gain)}, and in {Percent(plan.Study.TTest.Level)} if there is none.";
        return new("estimates", "What one study might estimate",
            $"{counts} Each estimate is scaled to the planned spread, because the test uses the spread that each study finds.",
            palette =>
            {
                List<Layer> layers = [];
                Shade(nothing, limit, nothing.Last, ChartColor.Muted, 0.6);
                if (twoSided)
                {
                    Shade(nothing, nothing.First, -limit, ChartColor.Muted, 0.6);
                    Shade(expected, expected.First, -limit, ChartColor.Power, 0.22);
                    layers.Add(ChartMarks.Limit(-limit));
                }

                Shade(expected, limit, expected.Last, ChartColor.Power, 0.22);
                layers.Add(ChartMarks.Limit(limit));
                layers.Add(Line(nothing, ChartColor.Muted));
                layers.Add(Line(expected, ChartColor.Power));
                return Panel.Create([.. layers]).WithX(ChartMarks.Amounts(first, last, "Estimated gain, scaled (points)"))
                    .WithY(ChartMarks.Densities(double.Max(nothing.Highest, expected.Highest)));

                void Shade(EstimateCurve curve, double from, double to, ChartColor color, double opacity)
                {
                    if (from < to)
                    {
                        var x = Grid.Between(from, to, 61).ToArray();
                        layers.Add(ChartMarks.Fill(x, x.Select(curve.GetHeight), color, opacity, palette));
                    }
                }

                Layer Line(EstimateCurve curve, ChartColor color)
                {
                    var x = Grid.Between(curve.First, curve.Last, 361).ToArray();
                    return ChartMarks.Curve(x, x.Select(curve.GetHeight), color, palette);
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
    }

    private static StudyChart Sizes(StudyPlan plan)
    {
        var study = plan.Study;
        var (size, target) = (study.TTest.PlannedSize, study.Target.Target);
        var largest = NiceNumber.AtLeast(plan.BySize[^1].Size);
        List<(double X, double Y, ChartColor Color)> markers = [(size, plan.Planned.Power, ChartColor.Power)];
        var labels = ImmutableArray.CreateBuilder<ChartLabel>();
        var power = plan.Planned.Power;
        var isUncertain = plan.ProbabilityOfSuccess is not null;

        // Two lines that are this close have room for a label only above the upper one and below the lower one.
        const double close = 0.12;
        var ceiling = plan.SizeForSuccess?.Ceiling;
        labels.Add(ChartLabel.ForLine($"Target {Target(study.Target)}", target, isBelow: ceiling > target && ceiling < target + close));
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
            labels.Add(new(study.Words.Describe(enough), ChartLabel.At(enough, chance),
                [LabelPlace.Below, LabelPlace.BelowLeft, LabelPlace.BelowRight, LabelPlace.Above], ChartLabel.MarkerGap));
        }

        if (ceiling is { } highest)
        {
            labels.Add(ChartLabel.ForLine($"Highest possible {Percent(highest)}", highest,
                isBelow: target >= highest && target < highest + close));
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
                return Panel.Create([.. layers]).WithX(ChartMarks.Amounts(0, largest, study.Words.Name))
                    .WithY(ChartMarks.Chances());
            })
        {
            Legend = isUncertain
                ?
                [
                    new($"Power, if the gain is {Entered(study.Expected.Gain)}", ChartColor.Power),
                    new("Probability of success", ChartColor.Success),
                ]
                : [new($"Power, if the gain is {Entered(study.Expected.Gain)}", ChartColor.Power)],
            Labels = labels.ToImmutable(),
            Markers = [.. markers.Select(marker => (marker.X, marker.Y))],
        };
    }

    private static string SizesSubtitle(StudyPlan plan)
    {
        var study = plan.Study;
        var target = Target(study.Target);
        var matters = study.Goals.GainThatMatters;
        var counted = matters > 0 ? $" Only gains of at least {Points(matters)} count." : "";
        var forPower = plan.SizeForPower.Size is { } size
            ? $"If the gain is exactly {Entered(study.Expected.Gain)}, {study.Words.Describe(size)} {study.Words.Verb} enough for {target}."
            : $"If the gain is exactly {Entered(study.Expected.Gain)}, no size up to {Count(plan.SizeForPower.LargestSize)} reaches {target}.";
        return plan.SizeForSuccess switch
        {
            null => forPower,
            { Size: { } needed } => $"{forPower} Allowing for the uncertainty in the gain, it takes {Count(needed)}.{counted}",
            { Status: PlannedSizeStatus.LargestSizeTooSmall } tried =>
                $"{forPower} Allowing for the uncertainty in the gain, no size up to {Count(tried.LargestSize)} does.{counted}",
            _ => $"{forPower} Allowing for the uncertainty in the gain, no size is enough.{counted}",
        };
    }

    private static StudyChart Found(StudyPlan plan, double success)
    {
        var gains = plan.PlausibleGains;
        var highest = gains.Max(point => point.Density);
        var x = gains.Select(point => point.Gain).ToArray();
        var matters = plan.Study.Goals.GainThatMatters;
        var showsLimit = gains[0].Gain < matters && matters < gains[^1].Gain;
        var labels = ImmutableArray.CreateBuilder<ChartLabel>();
        if (showsLimit)
        {
            labels.Add(new($"{Percent(plan.ShareTooSmall)} below {Entered(matters)}", ChartLabel.AtTop(matters),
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
            $"All the gains you think plausible, split by whether a study with {plan.Study.Words.Describe(plan.Study.TTest.PlannedSize)} " +
            $"would find them. It finds {Percent(success)} overall and tends to miss the small ones." +
            (matters > 0 ? $" A gain below {Points(matters)} does not count, even if the study finds it." : ""),
            palette =>
            {
                List<Layer> layers =
                [
                    Mark.Band(x, gains.Select(point => point.Found).ToArray(), gains.Select(point => point.Density).ToArray())
                        .WithColor(palette[ChartColor.Muted]).WithOpacity(0.27),
                    ChartMarks.Fill(x, gains.Select(point => point.Found), ChartColor.Success, 0.4, palette),
                ];
                if (showsLimit)
                {
                    layers.Add(ChartMarks.Upright(matters));
                }

                layers.Add(ChartMarks.Curve(x, gains.Select(point => point.Density), ChartColor.Muted, palette));
                layers.Add(ChartMarks.Curve(x, gains.Select(point => point.Found), ChartColor.Success, palette));
                return Panel.Create([.. layers]).WithX(ChartMarks.Amounts(x[0], x[^1], "True gain (points)"))
                    .WithY(ChartMarks.Densities(highest));
            })
        {
            Legend = [new("Found", ChartColor.Success), new(matters > 0 ? "Missed or too small" : "Missed", ChartColor.Muted)],
            Labels = labels.ToImmutable(),
        };
    }

    private static StudyChart Differences(StudyPlan plan)
    {
        var study = plan.Study;
        var x = plan.ByGain.Select(point => point.Gain).ToArray();
        var (power, less) = (plan.Planned.Power, plan.PowerWithLargerSpread);
        var spread = Entered(study.Expected.StandardDeviation);
        var (smaller, larger) = (Rounded(plan.SmallerSpread), Rounded(plan.LargerSpread));
        var above = Reaches(point => point.SmallerSpread, 0.6);
        var below = Reaches(point => point.LargerSpread, 0.35);
        return new("differences", "If the gain or the spread is different",
            $"Power with {study.Words.Describe(study.TTest.PlannedSize)}. If the standard deviation is {larger} and not {spread}, power " +
            $"for a gain of {Entered(study.Expected.Gain)} falls from {Percent(power)} to {Percent(less)}.",
            palette => Panel.Create(
                [
                    ChartMarks.Across(study.Target.Target),
                    ChartMarks.Curve(x, plan.ByGain.Select(point => point.SmallerSpread), ChartColor.Muted, palette),
                    ChartMarks.Curve(x, plan.ByGain.Select(point => point.LargerSpread), ChartColor.Muted, palette),
                    ChartMarks.Curve(x, plan.ByGain.Select(point => point.AsPlanned), ChartColor.Power, palette),
                    .. ChartMarks.Marker(study.Expected.Gain, less, ChartColor.Muted, palette),
                    .. ChartMarks.Marker(study.Expected.Gain, power, ChartColor.Power, palette),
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
                ChartLabel.ForLine($"Target {Target(study.Target)}", study.Target.Target),
                new(Percent(less), ChartLabel.At(study.Expected.Gain, less),
                    [LabelPlace.BelowRight, LabelPlace.Right, LabelPlace.Below], ChartLabel.MarkerGap - 3),
                new($"SD {smaller}", ChartLabel.At(above.Gain, above.SmallerSpread), [LabelPlace.Left, LabelPlace.AboveLeft], 8),
                new($"SD {larger}", ChartLabel.At(below.Gain, below.LargerSpread), [LabelPlace.BelowRight, LabelPlace.Right], 5),
            ],
            Markers = [(study.Expected.Gain, power), (study.Expected.Gain, less)],
        };

        GainPoint Reaches(Func<GainPoint, double> value, double height) =>
            plan.ByGain.FirstOrDefault(point => value(point) >= height, plan.ByGain[^1]);
    }

    private static StudyChart Precision(StudyPlan plan, double narrow, PlannedSize needed)
    {
        var study = plan.Study;
        var (size, target) = (study.TTest.PlannedSize, study.Target.Target);
        var largest = NiceNumber.AtLeast(plan.BySize[^1].Size);
        var enough = needed.Size is { } found
            ? $"{study.Words.Describe(found)} {study.Words.Verb} enough for {Target(study.Target)}."
            : $"No size up to {Count(needed.LargestSize)} is enough for {Target(study.Target)}.";
        List<(double X, double Y)> markers = [(size, narrow)];
        var labels = ImmutableArray.CreateBuilder<ChartLabel>();
        labels.Add(new($"Planned: {Count(size)}", ChartLabel.At(size, 0), [LabelPlace.AboveRight, LabelPlace.AboveLeft], 6));
        labels.Add(ChartLabel.ForLine($"Target {Target(study.Target)}", target));
        labels.Add(new(Percent(narrow), ChartLabel.At(size, narrow),
            [LabelPlace.BelowRight, LabelPlace.Right, LabelPlace.AboveLeft, LabelPlace.Above], ChartLabel.MarkerGap - 3));
        if (needed.Size is { } shown && shown <= largest && shown != size)
        {
            markers.Add((shown, needed.Probability));
            labels.Add(new(study.Words.Describe(shown), ChartLabel.At(shown, needed.Probability),
                [LabelPlace.BelowRight, LabelPlace.Below, LabelPlace.BelowLeft, LabelPlace.Above], ChartLabel.MarkerGap));
        }

        return new("precision", "Chance of a narrow interval by size",
            $"With {study.Words.Describe(size)}, {Percent(narrow)} of studies give a {IntervalLevel(study.TTest.Level)} interval that is " +
            $"at most {Points(study.Goals.NarrowWidth)} wide. {enough} The true gain does not matter.",
            palette => Panel.Create(
                [
                    ChartMarks.Across(target),
                    ChartMarks.Stem(size, narrow, palette),
                    ChartMarks.Curve(plan.BySize.Select(point => (double)point.Size), plan.BySize.Select(point => point.Narrow!.Value),
                        ChartColor.Precision, palette),
                    .. markers.SelectMany(marker => ChartMarks.Marker(marker.X, marker.Y, ChartColor.Precision, palette)),
                ])
                .WithX(ChartMarks.Amounts(0, largest, study.Words.Name)).WithY(ChartMarks.Chances()))
        {
            Legend = [new($"At most {Points(study.Goals.NarrowWidth)} wide", ChartColor.Precision)],
            Labels = labels.ToImmutable(),
            Markers = [.. markers],
        };
    }
}
