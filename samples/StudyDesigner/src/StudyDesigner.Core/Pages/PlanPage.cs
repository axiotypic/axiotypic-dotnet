// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics;
using StudyDesigner.Core.Charts;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Pages;

/// <summary>Puts the plan of a study with a t test into words and charts.</summary>
public static class PlanPage
{
    /// <summary>Creates the page.</summary>
    /// <param name="plan">The results.</param>
    public static StudyPage Create(StudyPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return new()
        {
            Inputs = plan.Inputs,
            Notice = GetNotice(plan),
            Tiles = GetTiles(plan),
            Charts = PlanCharts.Create(plan),
            Table = GetTable(plan),
        };
    }

    private static StudyNotice? GetNotice(StudyPlan plan)
    {
        var target = Target(plan.Inputs);
        return plan.SizeForSuccess switch
        {
            { Status: PlannedSizeStatus.OutOfReach } size => new(true, $"No size reaches {target}", WhyOutOfReach(plan, size)),
            { Status: PlannedSizeStatus.LargestSizeTooSmall } size =>
                new(true, $"No size up to {Count(size.LargestSize)} reaches {target}", WhyOutOfReach(plan, size)),
            _ => plan.SizeForPower.Size is null
                ? new(true, $"No size up to {Count(plan.SizeForPower.LargestSize)} reaches {target}",
                    "The gain is very small next to the standard deviation.")
                : null,
        };
    }

    private static string WhyOutOfReach(StudyPlan plan, PlannedSize size) =>
        $"The highest possible is {Percent(size.Ceiling)}, because {Percent(plan.ShareBelowZero)} of the plausible gains are below zero.";

    private static ImmutableArray<ResultTile> GetTiles(StudyPlan plan)
    {
        var inputs = plan.Inputs;
        var (target, unit) = (Target(inputs), SizeUnit(inputs.Design));
        var power = new ResultTile(
            "Power", Percent(plan.Planned.Power), $"if the gain is exactly {Points(inputs.Gain)}", ChartColor.Power);
        var exaggeration = new ResultTile("Exaggeration", plan.Planned.Exaggeration.ToString("N2", Culture) + "×",
            "average of significant results");
        if (plan is not { ProbabilityOfSuccess: { } success, SizeForSuccess: { } needed })
        {
            return
            [
                power,
                new("Smallest gain it finds", Rounded(plan.SmallestGain), $"points, with {target} power"),
                new($"Size for {target} power", Describe(plan.SizeForPower), unit),
                exaggeration,
            ];
        }

        return
        [
            power,
            new("Probability of success", Percent(success), "averaged over the plausible gains", ChartColor.Success),
            new($"Size for {target} success", Describe(needed), needed.Size is null
                ? $"The highest possible is {Percent(needed.Ceiling)}."
                : $"{unit}; {Describe(plan.SizeForPower)} for {target} power"),
            exaggeration,
        ];
    }

    private static string Describe(PlannedSize size) => size switch
    {
        { Size: { } needed } => Count(needed),
        { Status: PlannedSizeStatus.LargestSizeTooSmall } => "Over " + Count(size.LargestSize),
        _ => "None",
    };

    private static ResultTable GetTable(StudyPlan plan)
    {
        // About ten sizes say what the curves say.
        var rows = plan.BySize.Where((_, i) => i % int.Max(1, plan.BySize.Length / 10) == 0)
            .Append(new(plan.Inputs.PlannedSize, plan.Planned.Power, plan.ProbabilityOfSuccess))
            .Append(plan.BySize[^1]).DistinctBy(point => point.Size).OrderBy(point => point.Size);
        ImmutableArray<string> headings = [SizeName(plan.Inputs.Design), "Power"];
        return plan.ProbabilityOfSuccess is null
            ? new("Chances by size", "", headings, [.. rows.Select(point =>
                ImmutableArray.Create(Count(point.Size), Percent(point.Power)))])
            : new("Chances by size", "", [.. headings, "Probability of success"], [.. rows.Select(point =>
                ImmutableArray.Create(Count(point.Size), Percent(point.Power), Percent(point.Success!.Value)))]);
    }
}
