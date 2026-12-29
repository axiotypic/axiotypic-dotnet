// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What one method of a plan did with one study: its estimates, or why there are none. It never changes.</summary>
public sealed class MethodOutcome
{
    private readonly ImmutableArray<ReportedEffect> _effects;

    private MethodOutcome(MethodSpec method, ulong seed, MethodStatus status, string? reason, ImmutableArray<ReportedEffect> effects,
        MethodValues details, BoundAnalysis? source)
    {
        MethodId = method.Id;
        Status = status;

        // The text can come from someone else's file or program, and a reason is there to be shown.
        Reason = reason is null ? null : PlanText.ForRecord(reason);
        Details = details;
        Source = source;
        _effects = effects;

        // A method that never started drew nothing.
        Streams = HasStarted ? method.FindStreams(seed) : null;
    }

    /// <summary>Gets the name of the method in the plan.</summary>
    public string MethodId { get; }

    /// <summary>Gets what became of the method.</summary>
    public MethodStatus Status { get; }

    /// <summary>Gets why the method failed or was blocked, or null for another status. It can quote the study.</summary>
    /// <remarks>Each control character is an escape, such as \u000A for a line feed.</remarks>
    public string? Reason { get; }

    /// <summary>Gets one estimate for each estimand of the method, in the order of the plan. It is empty without success.</summary>
    public IReadOnlyList<ReportedEffect> Effects => _effects;

    /// <summary>Gets other values that the method reports, such as diagnostics.</summary>
    public MethodValues Details { get; }

    /// <summary>Gets the random streams that the plan and the seed gave to the method.</summary>
    /// <remarks>It is null if the method draws no random numbers, its streams are unknown, or it never started.</remarks>
    public PhiloxStreamRange? Streams { get; }

    /// <summary>Gets whether the method started, so that it can have drawn random numbers.</summary>
    internal bool HasStarted => Status is not (MethodStatus.NotAttempted or MethodStatus.Blocked);

    /// <summary>Gets the study that the outcome is about, or null in a record, which keeps no rows.</summary>
    internal BoundAnalysis? Source { get; }

    /// <summary>Describes a method that gave an estimate for each of its estimands.</summary>
    /// <param name="bound">The study that the method used.</param>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="effects">One estimate for each estimand of the method, in any order.</param>
    /// <param name="details">Other values, such as diagnostics, or null for none.</param>
    /// <exception cref="ArgumentException">The plan has no such method, or the estimates are not one for each of its
    /// estimands, or the check blocked the method.</exception>
    public static MethodOutcome Succeeded(BoundAnalysis bound, string methodId, ReportedEffect[] effects, MethodValues? details = null)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return Create(bound, methodId, MethodStatus.Succeeded, null, effects, details);
    }

    /// <summary>Describes a method that started and gave no estimates.</summary>
    /// <param name="bound">The study that the method used.</param>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="reason">Why it failed.</param>
    /// <param name="details">Other values, such as diagnostics, or null for none.</param>
    /// <exception cref="ArgumentException">The plan has no such method, the check blocked it, or the reason is blank or is not
    /// valid text.</exception>
    public static MethodOutcome Failed(BoundAnalysis bound, string methodId, string reason, MethodValues? details = null) =>
        Create(bound, methodId, MethodStatus.Failed, PlanText.Require(reason, nameof(reason)), [], details);

    /// <summary>Describes a method that a rule stopped before it started.</summary>
    /// <param name="bound">The study that the method would have used.</param>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="reason">The rule.</param>
    /// <exception cref="ArgumentException">The plan has no such method, or the reason is blank or is not valid text.</exception>
    public static MethodOutcome Blocked(BoundAnalysis bound, string methodId, string reason) =>
        Create(bound, methodId, MethodStatus.Blocked, PlanText.Require(reason, nameof(reason)), [], null);

    /// <summary>Describes a method that the caller stopped.</summary>
    /// <param name="bound">The study that the method used.</param>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <exception cref="ArgumentException">The plan has no such method, or the check blocked it.</exception>
    public static MethodOutcome Canceled(BoundAnalysis bound, string methodId) =>
        Create(bound, methodId, MethodStatus.Canceled, null, [], null);

    /// <summary>Describes an outcome for a record. The caller has checked that the reason suits the status.</summary>
    /// <exception cref="ArgumentException">The estimates are not one for each estimand of the method.</exception>
    internal static MethodOutcome ForRecord(MethodSpec method, ulong seed, MethodStatus status, string? reason = null,
        ReportedEffect[]? effects = null, MethodValues? details = null) =>
        new(method, seed, status, reason, status == MethodStatus.Succeeded ? InOrder(method, effects ?? []) : [], details ?? MethodValues.Empty, null);

    /// <summary>Copies the outcome without its link to the rows of the study.</summary>
    // The effects are already checked and in plan order. Drop the reference to the study and keep the immutable array.
    internal MethodOutcome ForRecord(MethodSpec method, ulong seed) => new(method, seed, Status, Reason, _effects, Details, null);

    private static MethodOutcome Create(BoundAnalysis bound, string methodId, MethodStatus status, string? reason,
        ReportedEffect[] effects, MethodValues? details)
    {
        ArgumentNullException.ThrowIfNull(bound);
        ArgumentNullException.ThrowIfNull(methodId);
        var method = bound.Plan.FindMethod(methodId)
            ?? throw new ArgumentException($"The plan has no method {PlanText.Show(methodId)}.", nameof(methodId));
        if (status != MethodStatus.Blocked && bound.IsBlocked(methodId))
        {
            throw new ArgumentException($"The check blocked {PlanText.Show(methodId)} for this study, so it must not run. Record it with Blocked.",
                nameof(methodId));
        }

        return new MethodOutcome(method, bound.Request.Seed, status, reason,
            status == MethodStatus.Succeeded ? InOrder(method, effects) : [], details ?? MethodValues.Empty, bound);
    }

    private static ImmutableArray<ReportedEffect> InOrder(MethodSpec method, ReportedEffect[] effects)
    {
        var found = new Dictionary<string, ReportedEffect>(StringComparer.Ordinal);
        foreach (var effect in effects)
        {
            ArgumentNullException.ThrowIfNull(effect, nameof(effects));
            if (!found.TryAdd(effect.EstimandId, effect))
            {
                throw new ArgumentException($"There are two estimates for {PlanText.Show(effect.EstimandId)}.", nameof(effects));
            }
        }

        var ordered = method.EstimandIds.Select(id => found.GetValueOrDefault(id)
            ?? throw new ArgumentException($"The method {PlanText.Show(method.Id)} has no estimate for {PlanText.Show(id)}.", nameof(effects))).ToImmutableArray();
        return ordered.Length == effects.Length ? ordered
            : throw new ArgumentException($"There is an estimate that the plan does not ask {PlanText.Show(method.Id)} for.", nameof(effects));
    }
}
