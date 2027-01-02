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
    /// <param name="inputs">The inputs that the results belong to.</param>
    /// <param name="plan">The results.</param>
    public static StudyPage Create(StudyInputs inputs, StudyPlan plan)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(plan);
        return new()
        {
            Inputs = inputs,
            Notice = GetNotice(plan),
            Tiles = GetTiles(plan),
            Charts = PlanCharts.Create(plan),
            Table = GetTable(plan),
        };
    }

    private static StudyNotice? GetNotice(StudyPlan plan)
    {
        var target = Target(plan.Study.Target);
        return plan.SizeForSuccess switch
        {
            { Status: PlannedSizeStatus.OutOfReach } size => new(true, $"No size reaches {target}",
                $"The highest possible is {Percent(size.Ceiling)}, because {Percent(plan.ShareBelowZero)} of the plausible gains are below zero."),
            { Status: PlannedSizeStatus.LargestSizeTooSmall } size => new(true, $"No size up to {Count(size.LargestSize)} reaches {target}",
                $"A larger one would, because the highest possible is {Percent(size.Ceiling)}."),
            _ => plan.SizeForPower.Size is null
                ? new(true, $"No size up to {Count(plan.SizeForPower.LargestSize)} reaches {target}",
                    "The gain is very small next to the standard deviation.")
                : null,
        };
    }

    private static ImmutableArray<ResultTile> GetTiles(StudyPlan plan)
    {
        var study = plan.Study;
        var (target, unit) = (Target(study.Target), study.Words.Unit);
        var power = new ResultTile(
            "Power", Percent(plan.Planned.Power), $"if the gain is exactly {Points(study.Expected.Gain)}", ChartColor.Power);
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
            .Append(new(plan.Study.TTest.PlannedSize, plan.Planned.Power, plan.ProbabilityOfSuccess))
            .Append(plan.BySize[^1]).DistinctBy(point => point.Size).OrderBy(point => point.Size);
        ImmutableArray<string> headings = [plan.Study.Words.Name, "Power"];
        var table = plan.ProbabilityOfSuccess is null
            ? new ResultTable("Chances by size", "", headings, [.. rows.Select(point =>
                ImmutableArray.Create(Count(point.Size), Percent(point.Power)))])
            : new("Chances by size", "", [.. headings, "Probability of success"], [.. rows.Select(point =>
                ImmutableArray.Create(Count(point.Size), Percent(point.Power), Percent(point.Success!.Value)))]);
        return table with { RepeatsCharts = true };
    }
}
