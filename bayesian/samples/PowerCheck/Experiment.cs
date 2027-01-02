// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.Sampling;
using static Axiotypic.Statistics.Bayesian.Samples.Planning.PowerPlan;

namespace Axiotypic.Statistics.Bayesian.Samples.Planning;

internal static class Experiment
{
    internal static Model Analysis(double difference, double noise, double priorSd)
    {
        var model = new Model();
        var gain = model.Parameter("gain", new Normal(0, priorSd));
        model.Observe("difference", new Normal(gain, noise), [difference]);
        return model;
    }

    internal static void Run(Stream destination, PowerPlan plan, Func<double, double, double, Model> analysis,
        CancellationToken token)
    {
        plan.CheckStreams();
        var settings = plan.Settings();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var primary = StudySimulation.Run([GroupSize], plan.Studies, Seed,
            generate: (_, random) => new SimulatedStudy<double>(Generate(random), TrueGain),
            analyze: Analyze, maxDegreeOfParallelism: plan.Workers, cancellationToken: stop.Token)[0];

        List<StudySimulationReport<double>> reports = [primary];
        if (plan.RetrySeed is { } seed)
        {
            // Use the second stream for the fit only. A real cancellation leaves the retry unstarted.
            var failed = primary.Outcomes[RetryStudy].Status == StudyStatus.Failed;
            var retry = StudySimulation.Run([GroupSize], 1, seed,
                generate: (_, _) => new SimulatedStudy<double>(Replay(RetryStudy), TrueGain),
                analyze: Fit, maxDegreeOfParallelism: 1, cancellationToken: failed ? token : new CancellationToken(canceled: true));
            reports.Add(retry[0]);
        }

        StudySimulation.Save(destination, reports, [new("probability", probability => probability)], settings);

        double Analyze(double difference, StudyReplicate study, CancellationToken cancellationToken)
        {
            if (plan.Scenario == "interrupt")
            {
                if (study.Index == RetryStudy)
                {
                    throw new InvalidOperationException("Injected fit failure");
                }

                if (study.Index == 3)
                {
                    var model = analysis(difference, DifferenceSd, PriorSd);
                    NutsSampler.Sample(new InterruptFit(model.Compile(), stop), Sampler(study.AnalysisSeed),
                        cancellationToken: cancellationToken);
                    throw new InvalidOperationException("The sampler missed the cancellation.");
                }
            }

            return Fit(difference, study, cancellationToken);
        }

        double Fit(double difference, StudyReplicate study, CancellationToken cancellationToken)
        {
            var model = analysis(difference, DifferenceSd, PriorSd);
            var fit = model.Sample(Sampler(study.AnalysisSeed), cancellationToken: cancellationToken);
            fit.CheckSampling(null, cancellationToken).ThrowIfFailed();
            var probability = fit["gain"].Probability(value => value > 0);
            cancellationToken.ThrowIfCancellationRequested();
            return probability;
        }
    }

    internal static PowerPlan Check(SavedStudies studies)
    {
        var plan = PowerPlan.Create(studies.Settings.GetValueOrDefault("scenario") ?? "");
        if (int.TryParse(studies.Settings.GetValueOrDefault("workers"), CultureInfo.InvariantCulture, out var workers)
            && workers > 0 && workers <= plan.Workers)
        {
            plan = plan with { Workers = workers };
        }

        var expected = plan.Settings();
        var primary = studies.Reports[0];
        if (studies.Settings.Count != expected.Count || expected.Any(pair => studies.Settings.GetValueOrDefault(pair.Key) != pair.Value)
            || studies.ValueNames is not ["probability"] || primary.Seed != Seed || primary.Size != GroupSize
            || primary.Scheduled != plan.Studies || studies.Reports.Count != (plan.RetrySeed.HasValue ? 2 : 1))
        {
            throw new InvalidDataException("The settings or studies do not match the plan.");
        }

        if (plan.RetrySeed is { } seed)
        {
            var retry = studies.Reports[1];
            if (retry.Seed != seed || retry.Size != GroupSize || retry.Scheduled != 1
                || (retry.NotStarted == 0 && primary.Outcomes[RetryStudy].Status != StudyStatus.Failed))
            {
                throw new InvalidDataException("The retry does not match the plan.");
            }
        }

        var outcomes = studies.Reports.SelectMany(report => report.Outcomes);
        CheckStreams(outcomes.Select(row => row.Study.AnalysisSeed));
        foreach (var row in outcomes)
        {
            if ((row.Truth.HasValue && row.Truth != TrueGain)
                || (row.TryGetResult(out var result) && result["probability"] is not (>= 0 and <= 1)))
            {
                throw new InvalidDataException("Unexpected gain or probability.");
            }
        }

        return plan;
    }

    // Stop during a chain, independently of the speed of the computer.
    private sealed class InterruptFit(CompiledModel model, CancellationTokenSource stop) : ILogDensity
    {
        private int _calls;
        public int CoordinateCount => model.CoordinateCount;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            if (++_calls == 1000)
            {
                stop.Cancel();
            }

            return model.Evaluate(position, gradient);
        }
    }
}
