// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

namespace StudyDesigner.Core.Simulation;

/// <summary>
/// Makes up many studies, analyzes each one as the real one will be analyzed, and counts how many reach each goal. The analysis
/// never sees what is true.
/// </summary>
public static class PosteriorSimulation
{
    /// <summary>The number of studies that one size needs.</summary>
    /// <param name="inputs">Inputs for a posterior probability without problems.</param>
    public static int StudiesPerSize(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return (inputs.GainIsUncertain ? 3 : 2) * (int)inputs.Studies;
    }

    /// <summary>
    /// Simulates the studies of one size. The results depend only on the inputs and the size, so a caller can show each size as it
    /// finishes.
    /// </summary>
    /// <param name="inputs">Inputs for a posterior probability without problems.</param>
    /// <param name="size">The number of people in each group.</param>
    /// <param name="progress">Counts the studies that have finished.</param>
    /// <param name="workers">How many studies to analyze at once.</param>
    /// <param name="cancellationToken">Stops the simulation.</param>
    /// <exception cref="OperationCanceledException">The simulation was stopped. A part of a size is not a result.</exception>
    public static SimulatedSize Run(StudyInputs inputs, int size, SimulationProgress progress, int workers,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(progress);
        if (inputs.Analysis != AnalysisKind.PosteriorProbability || inputs.GetProblems() is not [])
        {
            throw new ArgumentException(
                "The inputs are not complete, or they are not for a posterior probability.", nameof(inputs));
        }

        var nothing = Simulate(_ => 0);
        var expected = Simulate(_ => inputs.Gain);
        var beliefs = new NormalDistribution(inputs.Gain, inputs.GainIsUncertain ? inputs.GainStandardDeviation : 1);
        var uncertain = inputs.GainIsUncertain ? Simulate(beliefs.Sample) : null;
        StudySimulationReport<StudyAnswer>[] all = uncertain is null ? [nothing, expected] : [nothing, expected, uncertain];
        var found = CountGoals(expected, inputs.ClaimAbove, inputs.NarrowWidth);
        var uncertainFound = uncertain is null ? null : CountGoals(uncertain, inputs.ClaimAbove, inputs.NarrowWidth);
        return new()
        {
            Size = size,
            FalseClaims = CountGoals(nothing, inputs.ClaimAbove, inputs.NarrowWidth).Claims,
            Claims = found.Claims,
            NarrowClaims = found.NarrowClaims,
            Narrow = found.Narrow,
            Success = uncertainFound?.Success,
            UncertainNarrowClaims = uncertainFound?.NarrowClaims,
            WithoutAnswer = all.Sum(report => report.Failed),
            Studies = StudiesPerSize(inputs),
        };

        StudySimulationReport<StudyAnswer> Simulate(Func<IRandomSource, double> drawGain)
        {
            var report = StudySimulation.Run([size], (int)inputs.Studies, (ulong)inputs.Seed,
                (people, random) =>
                {
                    var gain = drawGain(random);
                    return new SimulatedStudy<StudyData>(StudyData.Draw(inputs, people, gain, random), gain);
                },
                (data, study, token) => Analyze(inputs, data, study.AnalysisSeed, token),
                workers, progress.AddPart(), cancellationToken)[0];

            // A canceled run returns the studies that it had finished.
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfBroken(report);
            return report;
        }
    }

    /// <summary>Counts the studies that reach each goal. Only a claim of a gain that is there is a success.</summary>
    /// <param name="report">The simulated studies of one size.</param>
    /// <param name="claimAbove">A study claims a gain if its probability is above this.</param>
    /// <param name="narrowWidth">An interval that is no wider than this is narrow.</param>
    internal static GoalShares CountGoals(StudySimulationReport<StudyAnswer> report, double claimAbove, double narrowWidth)
    {
        return new(
            SimulatedShare.Count(report, Claims),
            SimulatedShare.Count(report, IsNarrow),
            SimulatedShare.Count(report, answer => Claims(answer) && IsNarrow(answer)),
            SimulatedShare.Count(report, Claims, static gain => gain > 0));

        bool Claims(StudyAnswer answer) => answer.ProbabilityOfGain > claimAbove;

        bool IsNarrow(StudyAnswer answer) => answer.Width <= narrowWidth;
    }

    /// <summary>
    /// Throws if a study failed for another reason than an unsound fit. The simulation counts every exception as a failed study,
    /// but a fault in the program says nothing about the design.
    /// </summary>
    internal static void ThrowIfBroken(StudySimulationReport<StudyAnswer> report)
    {
        var fault = report.Outcomes.Select(outcome => outcome.Failure)
            .FirstOrDefault(failure => failure is not (null or UnsoundFitException));
        if (fault is not null)
        {
            throw new InvalidOperationException("A simulated study could not be analyzed.", fault);
        }
    }

    private static StudyAnswer Analyze(StudyInputs inputs, StudyData data, ulong seed, CancellationToken cancellationToken)
    {
        // The simulation already runs several studies at once, so each fit gets one worker.
        var options = new NutsOptions(seed) { Warmup = 500, Draws = 1000, MaxDegreeOfParallelism = 1 };
        var fit = CreateModel(inputs, data).Sample(options, cancellationToken: cancellationToken);

        // A study without a sound fit has no answer. The simulation counts it as missing.
        if (!fit.CheckSampling(null, cancellationToken).Passed)
        {
            throw new UnsoundFitException();
        }

        var gain = fit["gain"];
        return new(gain.Probability(points => points > 0), gain.Quantile(0.975) - gain.Quantile(0.025));
    }

    /// <summary>Declares the model that analyzes one study.</summary>
    /// <param name="inputs">The inputs, which give the priors.</param>
    /// <param name="data">The scores of the study.</param>
    internal static Model CreateModel(StudyInputs inputs, StudyData data)
    {
        var model = new Model();
        var gain = model.Parameter("gain", new Normal(inputs.PriorMean, inputs.PriorStandardDeviation));
        var noise = model.Parameter("noise", new HalfNormal(2 * inputs.StandardDeviation));
        if (data.Usual is not { } usual)
        {
            model.Observe("change", new Normal(gain, noise), data.Changed);
            return model;
        }

        // The center is halfway between the two groups. The sampler moves more easily than with the mean of one group.
        var center = model.Parameter("center", new Normal(0, 2 * inputs.StandardDeviation));
        model.Observe("usual", new Normal(center - (gain / 2), noise), usual);
        model.Observe("changed", new Normal(center + (gain / 2), noise), data.Changed);
        return model;
    }
}
