// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Kinds;

/// <summary>The inputs of <see cref="PrecisionStudy"/>.</summary>
internal sealed record PrecisionInputs : StudyInputs
{
    public override StudyKind Kind => PrecisionStudy.Instance;

    public double People { get; init; } = double.NaN;

    /// <summary>The standard deviation of reading and of spelling.</summary>
    public ImmutableArray<double> Spreads { get; init; } = [10, 20];

    public override ImmutableArray<InputProblem> GetProblems()
    {
        var problems = new ProblemList();
        if (double.IsNaN(People))
        {
            problems.Add(new(nameof(People), "Enter the number of people.") { Start = "Start with the people" });
        }
        else
        {
            problems.Require(nameof(People), Amounts.IsWhole(People, 2, 1000), "Enter a whole number from 2 to 1,000.");
        }

        problems.Require(nameof(Spreads), Spreads.All(spread => Amounts.IsPositive(spread)), "Enter two numbers above 0.");
        return problems.ToImmutable();
    }
}
