// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Kinds;

/// <summary>The inputs of a study of one or two means.</summary>
/// <param name="Study">Who takes part.</param>
public sealed record MeansInputs(MeansStudy Study) : StudyInputs
{
    /// <inheritdoc/>
    public override StudyKind Kind => Study;

    /// <summary>What is true.</summary>
    public ExpectedGain Expected { get; init; } = new();

    /// <summary>How the finished study is analyzed.</summary>
    public AnalysisKind Analysis { get; init; }

    /// <summary>The t test. It stays here while a person looks at the other analysis.</summary>
    public TTestInputs TTest { get; init; } = new();

    /// <summary>The Bayesian analysis. It stays here while a person looks at the other one.</summary>
    public BayesianInputs Bayesian { get; init; } = new();

    /// <summary>The chance of success that is wanted.</summary>
    public TargetChance Target { get; init; } = new();

    /// <summary>The gain that matters and the width of a narrow interval.</summary>
    public StudyGoals Goals { get; init; } = new();

    // The simulation counts every gain as a success, so only the t test asks for the gain that matters.
    internal bool UsesGainThatMatters => Analysis == AnalysisKind.PValue && Expected.GainIsUncertain;

    internal bool UsesNarrowWidth => Analysis == AnalysisKind.PosteriorProbability || TTest.HasWidth;

    /// <inheritdoc/>
    public override ImmutableArray<InputProblem> GetProblems()
    {
        var problems = new ProblemList();
        Expected.Check(problems);
        if (Analysis == AnalysisKind.PValue)
        {
            TTest.Check(problems, smallestSize: 2, Target);
        }
        else
        {
            Bayesian.Check(problems, Target);
        }

        Goals.Check(problems, UsesGainThatMatters, UsesNarrowWidth);

        return problems.ToImmutable();
    }

    /// <inheritdoc/>
    public override SharedParts Share(SharedParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return parts.With(Expected).With(Analysis).With(TTest).With(Bayesian).With(Target).With(Goals);
    }

    /// <inheritdoc/>
    public override StudyInputs Take(SharedParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return this with
        {
            Expected = parts.Get(Expected),
            Analysis = parts.Get(Analysis),
            TTest = parts.Get(TTest),
            Bayesian = parts.Get(Bayesian),
            Target = parts.Get(Target),
            Goals = parts.Get(Goals),
        };
    }

    /// <summary>The study as the planner of t tests needs it.</summary>
    /// <exception cref="InvalidOperationException">The inputs are not complete, or they are for the other analysis.</exception>
    public TTestStudy ToTTest() => Analysis == AnalysisKind.PValue && GetProblems() is []
        ? new(Study.Design) { Expected = Expected, TTest = TTest, Target = Target, Goals = Goals, Words = Study.Words }
        : throw new InvalidOperationException("The inputs are not complete, or they are not for a p-value.");
}
