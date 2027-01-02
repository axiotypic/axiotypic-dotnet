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
        var (target, matters) = (Target(plan.Study.Target), plan.Study.Goals.GainThatMatters);
        return plan.SizeForSuccess switch
        {
            { Status: PlannedSizeStatus.OutOfReach } size => new(true, $"No size reaches {target}",
                $"The highest possible is {Percent(size.Ceiling)}, because {Percent(plan.ShareTooSmall)} of the plausible gains are " +
                $"below {(matters > 0 ? Points(matters) : "zero")}."),
            { Status: PlannedSizeStatus.LargestSizeTooSmall } size => new(true, $"No size up to {Count(size.LargestSize)} reaches {target}",
                $"A larger one would, because the highest possible is {Percent(size.Ceiling)}."),
            _ => plan.SizeForPower.Size is null
                ? new(true, $"No size up to {Count(plan.SizeForPower.LargestSize)} reaches {target}",
                    "The gain is very small next to the standard deviation.")
                : null,
        };
    }

    private static ImmutableArray<ResultTile> GetTiles(StudyPlan plan) => [.. GetTestTiles(plan), .. GetTwoSidedTiles(plan)];

    private static ImmutableArray<ResultTile> GetTestTiles(StudyPlan plan)
    {
        var study = plan.Study;
        var (target, unit) = (Target(study.Target), study.Words.Unit);
        var matters = study.Goals.GainThatMatters;
        var sides = study.TTest.Claim == StudyClaim.GainOnly ? "one-sided" : "two-sided";
        var power = new ResultTile("Power", Percent(plan.Planned.Power),
            $"of a {sides} test, if the gain is exactly {Points(study.Expected.Gain)}", ChartColor.Power);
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
            new("Probability of success", Percent(success),
                matters > 0 ? $"that the gain is at least {Points(matters)} and the study finds it" : "averaged over the plausible gains",
                ChartColor.Success),
            new($"Size for {target} success", Describe(needed), needed.Size is null
                ? $"The highest possible is {Percent(needed.Ceiling)}."
                : $"{unit}; {Describe(plan.SizeForPower)} for {target} power"),
            exaggeration,
        ];
    }

    // A one-sided test can claim only gains, and its interval has only one end, so neither question applies to it.
    private static ImmutableArray<ResultTile> GetTwoSidedTiles(StudyPlan plan)
    {
        if (plan is not { ProbabilityOfNarrowInterval: { } narrow, SizeForNarrowInterval: { } needed })
        {
            return [];
        }

        var study = plan.Study;
        var enough = needed.Size is { } size ? study.Words.Describe(size) : $"over {Count(needed.LargestSize)} {study.Words.Unit}";
        return
        [
            new("Narrow interval", Percent(narrow), $"{IntervalLevel(study.TTest.Level)} interval at most " +
                $"{Points(study.Goals.NarrowWidth)} wide; {enough} for {Target(study.Target)}", ChartColor.Precision),
            new("Wrong direction", Percent(plan.Planned.WrongSignRate),
                $"of significant results are losses, if the gain is exactly {Points(study.Expected.Gain)}"),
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
            .Append(new(plan.Study.TTest.PlannedSize, plan.Planned.Power, plan.ProbabilityOfSuccess, plan.ProbabilityOfNarrowInterval))
            .Append(plan.BySize[^1]).DistinctBy(point => point.Size).OrderBy(point => point.Size);
        List<(string Heading, Func<SizePoint, string> GetCell)> columns =
            [(plan.Study.Words.Name, point => Count(point.Size)), ("Power", point => Percent(point.Power))];
        if (plan.ProbabilityOfSuccess is not null)
        {
            columns.Add(("Probability of success", point => Percent(point.Success!.Value)));
        }

        if (plan.ProbabilityOfNarrowInterval is not null)
        {
            columns.Add(("Narrow interval", point => Percent(point.Narrow!.Value)));
        }

        return new("Chances by size", "", [.. columns.Select(column => column.Heading)],
            [.. rows.Select(point => columns.Select(column => column.GetCell(point)).ToImmutableArray())])
        {
            RepeatsCharts = true,
        };
    }
}
