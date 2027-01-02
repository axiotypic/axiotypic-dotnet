// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Charts;

namespace StudyDesigner.Core.Pages;

/// <summary>Everything that the results part of the page shows. An app only has to lay it out.</summary>
public sealed record StudyPage
{
    /// <summary>The inputs that the results belong to.</summary>
    public required StudyInputs Inputs { get; init; }

    /// <summary>A message above the results, or null.</summary>
    public StudyNotice? Notice { get; init; }

    /// <summary>The share of a running simulation that has finished, or null if none is running.</summary>
    public double? Progress { get; init; }

    /// <summary>The most important numbers.</summary>
    public ImmutableArray<ResultTile> Tiles { get; init; } = [];

    /// <summary>The charts.</summary>
    public ImmutableArray<StudyChart> Charts { get; init; } = [];

    /// <summary>The results by size. A page with charts shows the same numbers here, so that nobody needs to see the charts.</summary>
    public ResultTable? Table { get; init; }

    /// <summary>The page before there are results: what is still missing.</summary>
    /// <param name="inputs">Inputs with a problem.</param>
    public static StudyPage ForProblems(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);

        // A field shows only its first problem.
        ImmutableArray<InputProblem> problems = [.. inputs.GetProblems().DistinctBy(problem => problem.Field)];

        // The form does not mark an input that everybody starts without, so the page has to name it.
        var toStart = string.Join(' ', problems.Where(problem => problem.Start is not null).Select(problem => problem.Message));
        return new()
        {
            Inputs = inputs,
            Notice = problems switch
            {
                [{ Start: { } title }, ..] when problems.All(problem => problem.Start is not null) => new(false, title,
                    $"{toStart} The results appear here."),
                [var only] => new(true, "One input needs a change", only.Message),
                _ => new(true, "Some inputs need a change",
                    toStart.Length == 0 ? "Each of them says what to enter." : $"{toStart} Each input with a message says what to enter."),
            },
        };
    }
}
