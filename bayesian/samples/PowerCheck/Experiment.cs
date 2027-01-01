// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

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

    internal static PowerRecord Run(PowerPlan plan, int workers, Func<double, double, double, Model> analysis,
        CancellationToken token)
    {
        plan.Validate();
        var design = plan.Design;
        var interrupt = design.Scenario == "interrupt";
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var report = StudySimulation.Run([design.GroupSize], design.Studies, design.Seed,
            generate: (_, random) => new SimulatedStudy<double>(design.Generate(random), design.TrueGain),
            analyze: Analyze, maxDegreeOfParallelism: workers, cancellationToken: stop.Token)[0];

        var rows = new List<FitResult>();
        foreach (var outcome in report.Outcomes)
        {
            var job = plan.Jobs[outcome.Study.Index];
            if (outcome.Study.AnalysisSeed != job.FitSeed)
            {
                throw new InvalidOperationException("The analysis seed differs from the plan.");
            }

            rows.Add(new(job, outcome.Status, outcome.TryGetResult(out var value) ? value.Probability : null, outcome.Status switch
            {
                StudyStatus.NotStarted => "Canceled before the study started",
                StudyStatus.Canceled => "Canceled during the study",
                StudyStatus.Failed => outcome.Failure!.Message,
                _ => null
            }));
        }

        // Only the interruption demonstration requests a separate follow-up. Never resume a user-canceled run.
        if (interrupt)
        {
            var retry = plan.Jobs[^1];
            rows.Add(rows[retry.Study].Status == StudyStatus.Failed && !token.IsCancellationRequested
                ? Retry(retry)
                : new(retry, StudyStatus.NotStarted, null, "No failed fit to retry or user canceled"));
        }

        var rate = report.GetRate(result => result.Probability > design.Threshold, design.Level);
        var different = report.GetRate(result => (result.Probability > design.Threshold) != result.ExactClaim);
        var summary = new PowerSummary(report.Scheduled, report.Completed, rate.Met, different.Met,
            rate.Missing == 0 ? rate.Rate : null, rate.LowestRate, rate.HighestRate, rate.Lower, rate.Upper);
        return new(workers, [.. rows], summary);

        (double Probability, bool ExactClaim) Analyze(double difference, StudyReplicate study, CancellationToken cancellationToken)
        {
            var job = plan.Jobs[study.Index];
            if (interrupt && study.Index == 1)
            {
                throw new InvalidOperationException("Injected fit failure");
            }

            var model = analysis(difference, design.DifferenceSd, design.PriorSd);
            if (interrupt && study.Index == 3)
            {
                NutsSampler.Sample(new InterruptFit(model.Compile(), stop), design.Sampler.Options(job),
                    cancellationToken: cancellationToken);
                throw new InvalidOperationException("The sampler missed the cancellation.");
            }

            return (Fit(model, job, cancellationToken), design.ExactClaim(difference));
        }

        double Fit(Model model, Job job, CancellationToken cancellationToken)
        {
            var fit = model.Sample(design.Sampler.Options(job), cancellationToken: cancellationToken);
            fit.CheckSampling().ThrowIfFailed();
            var probability = fit["gain"].Probability(value => value > 0);
            cancellationToken.ThrowIfCancellationRequested();
            return probability;
        }

        FitResult Retry(Job job)
        {
            try
            {
                var difference = design.Replay(job.Study);
                var probability = Fit(analysis(difference, design.DifferenceSd, design.PriorSd), job, token);
                return new(job, StudyStatus.Completed, probability, null);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return new(job, StudyStatus.Canceled, null, "Canceled during retry");
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException or AggregateException)
            {
                return new(job, StudyStatus.Failed, null, error.Message);
            }
        }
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
