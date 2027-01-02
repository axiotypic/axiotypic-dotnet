// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics;

namespace StudyDesigner.Core.Kinds;

/// <summary>
/// The inputs of a study with a regression. A gain is what one standard deviation more of the cause adds to the outcome.
/// </summary>
/// <param name="Regression">The regression. A causal graph chose it, and a person cannot change it here.</param>
public sealed record RegressionInputs(RegressionDesign Regression) : StudyInputs
{
    /// <summary>
    /// The smallest gain, and the smallest standard deviation of the plausible gains. An effect in a causal graph can be the product
    /// of many small ones.
    /// </summary>
    internal const double SmallestGain = 1e-9;

    /// <inheritdoc/>
    public override StudyKind Kind => RegressionStudy.Instance;

    /// <summary>What is true.</summary>
    public ExpectedGain Expected { get; init; } = new();

    /// <summary>The t test of the coefficient.</summary>
    public TTestInputs TTest { get; init; } = new();

    /// <summary>The chance of success that is wanted.</summary>
    public TargetChance Target { get; init; } = new();

    /// <summary>The gain that matters and the width of a narrow interval.</summary>
    public StudyGoals Goals { get; init; } = new();

    /// <summary>The smallest study that has a t test. It needs people for each of its coefficients.</summary>
    internal int SmallestSize => Regression.Adjusted.Length + 4;

    /// <inheritdoc/>
    public override ImmutableArray<InputProblem> GetProblems()
    {
        var problems = new ProblemList();
        Expected.Check(problems, SmallestGain, "above 0, up to 100,000");
        TTest.Check(problems, SmallestSize, Target);
        Goals.Check(problems, Expected.GainIsUncertain, TTest.HasWidth);
        return problems.ToImmutable();
    }

    /// <inheritdoc/>
    public override SharedParts Share(SharedParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return parts.With(Expected).With(TTest).With(Target).With(Goals);
    }

    /// <inheritdoc/>
    public override StudyInputs Take(SharedParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return this with
        {
            Expected = parts.Get(Expected),
            TTest = parts.Get(TTest),
            Target = parts.Get(Target),
            Goals = parts.Get(Goals),
        };
    }

    /// <summary>The study as the planner of t tests needs it.</summary>
    /// <exception cref="InvalidOperationException">The inputs are not complete.</exception>
    public TTestStudy ToTTest() => GetProblems() is []
        ? new(new TestOfCoefficient(Regression.Spread, Regression.Adjusted.Length))
        {
            Expected = Expected,
            TTest = TTest,
            Target = Target,
            Goals = Goals,
            Words = RegressionStudy.Words,
        }
        : throw new InvalidOperationException("The inputs are not complete.");

    private sealed record TestOfCoefficient(double Spread, int Adjusted) : TTestDesign
    {
        public override StudyTest CreateTest(double standardDeviation, AlternativeHypothesis alternative, double level) =>
            StudyTest.ForRegression(standardDeviation * Spread, Adjusted, alternative, level);
    }
}
