// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Fits a model, and repeats the fit with one change at a time until it passes its checks or nothing is left to try.</summary>
/// <remarks>docs/bayesian-diagnosis/README.md has the trials behind the order of the changes.</remarks>
internal sealed class RepairLoop
{
    private const double RaisedTarget = 0.99;
    private const int RaisedDepth = 12;
    private const int Longer = 4;

    // A longer run has at least these, which are the defaults.
    private const int LeastWarmup = 500;
    private const int LeastDraws = 1000;

    // Below this share of what is known about a value, the data say less about it than its prior does.
    private const double EvenShare = 0.5;

    // Above this share, standardized values can diverge because the data fix them so well.
    private const double StrongShare = 0.9;

    private readonly CompiledModel _model;
    private readonly CoordinateChoice[] _choices;
    private readonly RepairPolicy _policy;
    private readonly IReadOnlyList<double[]>? _starts;
    private readonly CancellationToken _token;
    private readonly List<RepairAttempt> _attempts = [];
    private readonly HashSet<Plan> _tried = [];

    internal RepairLoop(CompiledModel model, RepairPolicy policy, IReadOnlyList<double[]>? starts, CancellationToken token) =>
        (_model, _choices, _policy, _starts, _token) = (model, model.CoordinateChoices, policy, starts, token);

    internal RepairedFit Run(NutsOptions options)
    {
        var plan = new Plan(options, new string('.', _choices.Length));
        // An error in the first fit belongs to the model or the settings, so the caller sees it as Sample shows it.
        var best = Fit(plan, null, RepairChange.None, long.MaxValue)!;
        // A first fit that is far too short says little about the work that a sound one needs.
        var limit = _policy.MaxRelativeWork * best.Attempt.LeapfrogSteps
            * Math.Max(1, (LeastWarmup + LeastDraws) / (options.Warmup + (double)options.Draws));
        while (!best.Check.Passed)
        {
            if (_attempts.Count == _policy.MaxAttempts)
            {
                return End(best, RepairOutcome.LimitReached);
            }

            if (Propose(best).Where(next => !_tried.Contains(next.Plan)).FirstOrDefault() is not { Plan: { } changed } proposal)
            {
                return End(best, RepairOutcome.NoChangeLeft);
            }

            var left = limit - _attempts.Sum(attempt => attempt.Work);
            if (left < (proposal.Change == RepairChange.Length ? best.Attempt.LeapfrogSteps * Growth(best.Plan, changed) : 1))
            {
                return End(best, RepairOutcome.LimitReached);
            }

            // The target counts its evaluations only if it has a limit, so even a policy without one gives it a number.
            var most = (long)Math.Min(left, long.MaxValue / 2);
            var next = Fit(changed, best, proposal.Change, most);
            if (next is null)
            {
                // This can be the last change, and then only the limit shows that more work could still have helped.
                if (_attempts[^1].Work >= most)
                {
                    return End(best, RepairOutcome.LimitReached);
                }

                continue;
            }

            if (next.Check.Passed)
            {
                return End(next, ChainRegion.IsMissed(next.Fit, _attempts.SelectMany(attempt => attempt.Regions)) ? RepairOutcome.RegionMissed : RepairOutcome.Passed);
            }

            if (IsProgress(best.Attempt, next.Attempt))
            {
                best = next;
            }
        }

        return End(best, RepairOutcome.Passed);
    }

    // Repairs can need each other, so a change that helps stays even if the fit still fails.
    private static bool IsProgress(RepairAttempt before, RepairAttempt after)
    {
        // No fit can pass with the warm-up that the one before had.
        if (after.Change == RepairChange.Warmup)
        {
            return true;
        }

        var (cleared, added) = (before.Warnings.Except(after.Warnings).Any(), after.Warnings.Except(before.Warnings).Any());
        if (cleared != added)
        {
            return cleared;
        }

        // A longer run is no more efficient, so there the effective sample size itself decides.
        return double.IsNaN(before.LowestEffectiveSampleSize) || (after.Change == RepairChange.Length
            ? after.LowestEffectiveSampleSize > before.LowestEffectiveSampleSize : after.Efficiency > before.Efficiency);
    }

    private static double Growth(Plan from, Plan to) =>
        (to.Options.Warmup + (double)to.Options.Draws) / (from.Options.Warmup + (double)from.Options.Draws);

    private RepairedFit End(Result kept, RepairOutcome outcome) =>
        new(kept.Fit, kept.Check, outcome, kept.Attempt, [.. _attempts], _choices);

    private Result? Fit(Plan plan, Result? parent, RepairChange change, long limit)
    {
        _tried.Add(plan);
        int? position = parent is null ? null : _attempts.IndexOf(parent.Attempt);
        var forms = _choices.Select((choice, i) => (choice.Name, Standardized: plan.IsStandardized(i, choice)))
            .ToDictionary(form => form.Name, form => form.Standardized ? ParameterCoordinates.Standardized : ParameterCoordinates.Values);
        var target = new SamplerCoordinates(_model, _choices.Where((_, i) => plan.Changed[i] == 'x'), limit);
        NutsSample sample;
        try
        {
            sample = NutsSampler.SampleChanged(target, plan.Options, _starts, _token);
        }
        catch (Exception error) when (parent is not null && !_token.IsCancellationRequested && error is not OutOfMemoryException)
        {
            // Another form can fail where the first did not. Keep the error, because the earlier fits are still of use.
            _attempts.Add(new RepairAttempt(position, change, plan.Options, forms)
            {
                Failure = error is AggregateException { InnerExceptions: [var cause, ..] } ? cause : error,
                LeapfrogSteps = target.Evaluations,
                Work = target.Evaluations,
            });
            return null;
        }

        var fit = sample.ToPosterior(_token);
        var check = fit.CheckSampling(_policy.Checks, _token);
        var steps = 0L;
        for (var chain = 0; chain < fit.Chains; chain++)
        {
            steps += fit.Warmup(chain)!.LeapfrogSteps;
            foreach (ref readonly var draw in fit.Statistics(chain))
            {
                steps += draw.LeapfrogSteps;
            }
        }

        var attempt = new RepairAttempt(position, change, plan.Options, forms)
        {
            Passed = check.Passed,
            Warnings = [.. check.Findings.Select(finding => finding.Diagnostic).Concat(check.Unavailable.Select(missing => missing.Diagnostic)).Distinct().Order()],
            LeapfrogSteps = steps,
            Work = target.Evaluations,
            LowestEffectiveSampleSize = FindLowestEss(fit),
            Regions = check.Passed ? [] : ChainRegion.Find(fit),
        };
        _attempts.Add(attempt);
        return new(plan, fit, check, attempt);
    }

    private double FindLowestEss(Posterior fit)
    {
        if (fit.Draws < 6)
        {
            return double.NaN;
        }

        var ranks = fit.QuantityRanks(new RankWorkspace(fit.Chains, fit.Draws), new SummaryCancellation(_token));
        return ranks.SelectMany(rank => (double[])[rank.BulkEffectiveSampleSize, rank.TailEffectiveSampleSize])
            .Where(ess => !double.IsNaN(ess)).DefaultIfEmpty(double.NaN).Min();
    }

    // Lists the changes that the warnings call for, the most promising first.
    private IEnumerable<(RepairChange Change, Plan Plan)> Propose(Result from)
    {
        // An undefined value comes from draws that never change, or from chains that never move. None of these changes helps.
        HashSet<SamplingDiagnostic> signs = [.. from.Check.Findings.Where(f => !double.IsNaN(f.Value)).Select(f => f.Diagnostic)];
        var tooShort = from.Check.Unavailable.Any(missing => !missing.IsIncomplete);
        var options = from.Plan.Options;
        if (signs.Count == 0 && !tooShort)
        {
            yield break;
        }

        // This can cause every other warning.
        if (_policy.AllowSettings && options.IsWarmupTooShortForScales)
        {
            yield return (RepairChange.Warmup, from.Plan with { Options = options with { Warmup = LeastWarmup } });
        }

        var unstable = signs.Contains(SamplingDiagnostic.Divergences) || signs.Contains(SamplingDiagnostic.Ebfmi);
        var shares = _policy.AllowCoordinates && _choices.Length > 0 ? _model.DataShares(from.Fit, _token) : [];
        foreach (var plan in Suit(from.Plan, shares, unstable))
        {
            yield return (RepairChange.Coordinates, plan);
        }

        if (_policy.AllowSettings)
        {
            if (unstable && options.TargetAcceptance < RaisedTarget)
            {
                yield return (RepairChange.TargetAcceptance, from.Plan with { Options = options with { TargetAcceptance = RaisedTarget } });
            }

            var tooDeep = signs.Contains(SamplingDiagnostic.MaximumDepthHits);
            if (!unstable && tooDeep && options.MaxDepth < RaisedDepth)
            {
                yield return (RepairChange.MaxDepth, from.Plan with { Options = options with { MaxDepth = RaisedDepth } });
            }

            // More draws from chains that stay apart could hide one of the regions.
            if (!unstable && !tooDeep && (tooShort || !CompiledModel.HasSeparateChains(from.Fit, _token)))
            {
                yield return (RepairChange.Length, from.Plan with
                {
                    Options = options with
                    {
                        Warmup = Math.Max(checked(Longer * options.Warmup), LeastWarmup),
                        Draws = Math.Max(checked(Longer * options.Draws), LeastDraws),
                    },
                });
            }
        }

        // The shares come from a fit that failed, so they can be wrong. Divergences point to the standardized form, and slow
        // chains to the values themselves.
        int[] order = [.. Enumerable.Range(0, shares.Length).OrderBy(i => from.Plan.IsStandardized(i, _choices[i]) == unstable)];
        foreach (var i in order)
        {
            yield return (RepairChange.Coordinates, from.Plan.Flip([i]));
        }
    }

    // Lists the changes of form that are likely to help. They cost less than a longer run, so they come before it.
    private IEnumerable<Plan> Suit(Plan plan, double[] shares, bool unstable)
    {
        if (shares is [var share])
        {
            // The other form repaired most failed fits whatever their share. But a higher target did better for standardized
            // values with divergences, unless the data fixed them well.
            return unstable && plan.IsStandardized(0, _choices[0]) && share < StrongShare ? [] : [plan.Flip([0])];
        }

        // The warnings cover the whole model, so they do not say which of several declarations is at fault. The shares do.
        int[] unsuited = [.. Enumerable.Range(0, shares.Length)
            .Where(i => plan.IsStandardized(i, _choices[i]) != shares[i] < EvenShare)
            .OrderByDescending(i => Math.Abs(shares[i] - EvenShare))];
        return unsuited.Length == 0 ? [] : [plan.Flip(unsuited), .. unsuited.Select(i => plan.Flip([i]))];
    }

    // The text has one character for each choice. An x means that the sampler uses the other form than the model.
    private sealed record Plan(NutsOptions Options, string Changed)
    {
        internal bool IsStandardized(int i, CoordinateChoice choice) => choice.IsStandardized != (Changed[i] == 'x');

        internal Plan Flip(int[] choices)
        {
            var changed = Changed.ToCharArray();
            foreach (var i in choices)
            {
                changed[i] = changed[i] == 'x' ? '.' : 'x';
            }

            return this with { Changed = new string(changed) };
        }
    }

    private sealed record Result(Plan Plan, Posterior Fit, SamplingCheck Check, RepairAttempt Attempt);
}
