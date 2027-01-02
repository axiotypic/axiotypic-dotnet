// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Charts;
using StudyDesigner.Core.Kinds;
using StudyDesigner.Core.Simulation;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Pages;

/// <summary>Puts a simulation into words and charts, before, during and after it.</summary>
public static class SimulationPage
{
    /// <summary>Creates the page.</summary>
    /// <param name="state">What is known so far.</param>
    public static StudyPage Create(SimulationState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var priors = SimulationCharts.Priors(state.Inputs);
        var hasStarted = state.Running is not null || !state.Finished.IsEmpty;
        return new()
        {
            Inputs = state.Inputs,
            Notice = GetNotice(state),
            Progress = state.Running is null ? null : state.Share,
            Tiles = state.Finished is [.., var largest] ? GetTiles(state.Inputs, largest) : [],
            Charts = hasStarted ? [SimulationCharts.Claims(state), priors] : [priors],
            Table = hasStarted ? GetTable(state) : null,
        };
    }

    private static StudyNotice? GetNotice(SimulationState state)
    {
        var (words, sizes) = (state.Inputs.Study.Words, state.Inputs.Bayesian.GetSizes());
        var studies = PosteriorSimulation.StudiesPerSize(state.Inputs);
        var ready = state.Finished.Length switch
        {
            0 => "",
            1 => $" The results for {Count(state.Finished[0].Size)} are ready.",
            _ => $" The results for {List([.. state.Finished.Select(size => size.Size)])} are ready.",
        };
        if (state.Running is { } running)
        {
            return new(false, $"Simulating {words.Describe(running)}",
                $"{Count(state.FinishedStudies)} of {Count(studies)} studies finished.{ready}", NoticeAction.Cancel);
        }

        if (state.IsStopped)
        {
            return new(false, "The simulation was stopped", $"Start it again to simulate every size.{ready}", NoticeAction.Simulate);
        }

        if (state.Finished.IsEmpty)
        {
            return new(false, "Ready to simulate",
                $"{Count(studies * sizes.Length)} studies in all, {Count((int)state.Inputs.Bayesian.Studies)} for each size and truth. "
                + "The results appear one size at a time.",
                NoticeAction.Simulate);
        }

        var missing = state.Finished.Sum(size => size.WithoutAnswer);
        return missing == 0
            ? null
            : new(true, $"{Count(missing)} of {Count(state.Finished.Sum(size => size.Studies))} studies have no answer",
                "Their fits did not pass the checks. Each share is a range that allows for what they could have shown.");
    }

    private static ImmutableArray<ResultTile> GetTiles(MeansInputs inputs, SimulatedSize size)
    {
        return
        [
            Tile($"Claims a gain of {Entered(inputs.Expected.Gain)}", size.Claims, ChartColor.Power),
            size.Success is { } success
                ? Tile("Probability of success", success, ChartColor.Success)
                : Tile("Claim and narrow interval", size.NarrowClaims, null),
            Tile("False claims", size.FalseClaims, ChartColor.Muted),
            Tile("Narrow interval", size.Narrow, null),
        ];

        ResultTile Tile(string label, SimulatedShare share, ChartColor? color) =>
            new(label, ShareText.Value(share), $"{ShareText.Interval(share)}, {inputs.Study.Words.Describe(size.Size)}", color);
    }

    private static ResultTable GetTable(SimulationState state)
    {
        var inputs = state.Inputs;
        var sizes = inputs.Bayesian.GetSizes();
        var gain = $"Gain of {Entered(inputs.Expected.Gain)}";
        List<(string Truth, string Goal, Func<SimulatedSize, SimulatedShare?> Get)> rows =
        [
            ("No gain", "Claims a gain", size => size.FalseClaims),
            (gain, "Claims a gain", size => size.Claims),
            (gain, "Claims a gain, with a narrow interval", size => size.NarrowClaims),
        ];
        if (inputs.Expected.GainIsUncertain)
        {
            rows.Add(("Uncertain gain", "Claims a gain that is there", size => size.Success));
            rows.Add(("Uncertain gain", "Claims a gain, with a narrow interval", size => size.UncertainNarrowClaims));
        }

        return new("All results", "Share of the simulated studies that reach each goal, with a 95% interval for the simulation error.",
            ["What is true", "Goal", .. sizes.Select(inputs.Study.Words.Describe)],
            [.. rows.Select(row => ImmutableArray.CreateRange([row.Truth, row.Goal, .. sizes.Select(size => Cell(size, row.Get))]))]);

        string Cell(int size, Func<SimulatedSize, SimulatedShare?> get) =>
            state.Finished.FirstOrDefault(result => result.Size == size) is { } finished && get(finished) is { } share
                ? ShareText.Cell(share)
                : state.Running == size ? "Running" : state.IsStopped ? "Not run" : "Waiting";
    }
}
