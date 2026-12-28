// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Regression;

/// <summary>A method of an <see cref="AnalysisPlan"/> that fits a logistic regression by maximum likelihood.</summary>
/// <remarks>
/// It reports each log odds ratio with a two-sided Wald interval: the estimate plus and minus a quantile of the standard normal
/// distribution times the standard error. The standard error comes from the model. The interval is an approximation that needs
/// enough successes and failures.
/// </remarks>
public static class WaldLogit
{
    /// <summary>The <see cref="MethodSpec.Kind"/> of this method. Compare it with that of a loaded plan to choose what to run.</summary>
    public const string Kind = "wald-logit";

    private const int Version = 1;
    /// <summary>The detail of each effect that has its standard error.</summary>
    internal const string StandardError = "standardError";

    private const string Level = "level";
    private const string MaxIterations = "maxIterations";
    private const string Tolerance = "tolerance";
    private const string RankTolerance = "rankTolerance";

    /// <summary>Describes the method for a plan.</summary>
    /// <param name="id">The name of the method, which must be the only one with that name in its plan.</param>
    /// <param name="options">The controls of the fit. The plan saves each one, so a later default does not change them.</param>
    /// <param name="level">The level of each interval, such as 0.95.</param>
    /// <param name="estimandIds">The names of one or more different estimands of the plan.</param>
    /// <exception cref="ArgumentException">A name is blank or is not valid text, or there is no estimand, or one is repeated.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A control is out of its range, or the level is not between 0 and 1.</exception>
    public static MethodSpec Plan(string id, CountFitOptions options, double level, params string[] estimandIds)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (level is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be between 0 and 1.");
        }

        var settings = MethodValues.Empty.With(Level, level).With(MaxIterations, options.MaxIterations).With(Tolerance, options.Tolerance);
        return MethodSpec.Create(id, Kind, Version, estimandIds)
            .WithSettings(options.RankTolerance is { } rank ? settings.With(RankTolerance, rank) : settings);
    }

    /// <summary>Runs the method on one study, with the settings in the plan.</summary>
    /// <remarks>
    /// The study can stop the method without an exception. Record <see cref="WaldLogitResult.Outcome"/> in each case.
    /// <list type="bullet">
    /// <item>It is <see cref="MethodStatus.Blocked"/> if the check blocked the method. Nothing is fitted.</item>
    /// <item>It is <see cref="MethodStatus.Failed"/> if the study gives no fit. The fit needs a design of full rank, and the
    /// check of the plan does not. A study can therefore be bound and then fail here.</item>
    /// <item>It is <see cref="MethodStatus.Canceled"/> if the caller cancels the fit.</item>
    /// </list>
    /// </remarks>
    /// <param name="bound">The study.</param>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <exception cref="ArgumentException">The plan has no such method, or the method is of another kind.</exception>
    /// <exception cref="NotSupportedException">The method has a version or settings that this library does not know, or it says
    /// that it draws random numbers.</exception>
    public static WaldLogitResult Run(BoundAnalysis bound, string methodId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bound);
        ArgumentNullException.ThrowIfNull(methodId);
        var isBlocked = bound.IsBlocked(methodId);
        var (method, options, level) = Read(bound.Plan, methodId);
        if (isBlocked)
        {
            var reasons = bound.Notes.Where(note => note.IsBlocking && note.MethodId == methodId).Select(note => note.ToString());
            return new(MethodOutcome.Blocked(bound, methodId, string.Join(" ", reasons)), null);
        }

        if (bound.Specification.Response is BinomialResponse counts && counts.Trials.IndexOf(0) is >= 0 and var row)
        {
            return new(MethodOutcome.Failed(bound, methodId, FormattableString.Invariant($"Row {row} has no trials. Leave out such rows.")), null);
        }

        RecordedFit<BinomialFit> fit;
        try
        {
            fit = GeneralizedLinearModel.FitBinomial(bound.Specification, options, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(MethodOutcome.Canceled(bound, methodId), null);
        }

        var details = MethodValues.Empty.With("fitStatus", fit.Record.Status.ToString()).With("iterations", fit.Record.Iterations);
        if (fit.Result.FailureReason is { } reason)
        {
            return new(MethodOutcome.Failed(bound, methodId, reason, details), fit);
        }

        var estimates = fit.GetFitOrThrow();
        var effects = method.EstimandIds.Select(id => Report(estimates, bound.Resolve(id), level)).ToArray();
        return new(MethodOutcome.Succeeded(bound, methodId, effects, details), fit);
    }

    private static ReportedEffect Report(BinomialFit fit, BoundEstimand estimand, double level)
    {
        var estimate = fit.Estimate(estimand.Contrast)[0];
        var (lower, upper) = estimate.GetConfidenceInterval(level);
        return ReportedEffect.Create(estimand.Estimand.Id, EstimateKind.MaximumLikelihood, estimate.Estimate, level, lower, upper,
            MethodValues.Empty.With(StandardError, estimate.StandardError));
    }

    /// <summary>Reads a method and its settings, which can come from someone else's file or from a later version.</summary>
    internal static (MethodSpec Method, CountFitOptions Options, double Level) Read(AnalysisPlan plan, string methodId)
    {
        var method = plan.FindMethod(methodId) ?? throw new ArgumentException(PlanText.Escape($"The plan has no method '{methodId}'."), nameof(methodId));
        if (method.Kind != Kind)
        {
            throw new ArgumentException(PlanText.Escape($"The method '{method.Id}' is of the kind '{method.Kind}', and not '{Kind}'."), nameof(methodId));
        }

        if (method.Version != Version)
        {
            throw Unknown(FormattableString.Invariant($"has version {method.Version}, and this library knows version {Version}"));
        }

        if (method.IsRandomized)
        {
            throw Unknown("says that it draws random numbers, and this kind of method draws none");
        }

        if (method.Settings.Names.FirstOrDefault(name => name is not (Level or MaxIterations or Tolerance or RankTolerance)) is { } other)
        {
            throw Unknown($"has a setting '{other}' that this library does not know");
        }

        var iterations = ReadNumber(MaxIterations, value => value is >= 1 and <= int.MaxValue && double.IsInteger(value));
        var options = new CountFitOptions
        {
            MaxIterations = (int)iterations,
            Tolerance = ReadNumber(Tolerance, IsFraction),
            RankTolerance = method.Settings.Names.Contains(RankTolerance) ? ReadNumber(RankTolerance, IsFraction) : null,
        };
        return (method, options, ReadNumber(Level, IsFraction));

        static bool IsFraction(double value) => value is > 0 and < 1;

        double ReadNumber(string name, Predicate<double> isValid) =>
            method.Settings.TryGetNumber(name, out var value) && isValid(value) ? value : throw Unknown($"has no valid value for '{name}'");

        NotSupportedException Unknown(string problem) => new(PlanText.Escape($"The method '{method.Id}' {problem}."));
    }
}
