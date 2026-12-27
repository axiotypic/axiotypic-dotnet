// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>A fitted model, or the reason why the data gave no estimates.</summary>
/// <remarks>
/// Match the cases to handle each reason, or call <see cref="GetFitOrThrow"/> when a failure is unexpected.
/// A default value holds no case.
/// </remarks>
/// <typeparam name="TFit">The type of the fitted model.</typeparam>
public union FitResult<TFit>(TFit, MissingData, RankDeficient, Separated, NotConverged)
    : IEquatable<FitResult<TFit>> where TFit : class
{
    /// <summary>Returns the fitted model, or throws an exception that gives the reason for the failure.</summary>
    /// <exception cref="InvalidOperationException">There is no fitted model.</exception>
    public TFit GetFitOrThrow() => Value as TFit ?? throw new InvalidOperationException(Value switch
    {
        MissingData missing => string.Create(CultureInfo.InvariantCulture,
            $"The model was not fitted. Missing input values: {missing.Observations.Count}."),
        RankDeficient { AliasedColumn: { } column } => $"The model was not fitted. Apart from rounding, the column " +
            $"'{column.DisplayName}' is zero, constant or a combination of the columns before it. If it repeats them, remove it. " +
            "If the values of this column or a column before it are close together for their size, such as time stamps, subtract " +
            "the first value from each. Beside a start time, use a duration instead of an end time.",
        RankDeficient => "The model was not fitted. The columns are linearly dependent, or too close to it for the solver, " +
            "or there are more columns than rows.",
        Separated separated => string.Create(CultureInfo.InvariantCulture,
            $"The model was not fitted. The likelihood has no finite maximum. Iterations: {separated.Iterations}."),
        NotConverged stopped => string.Create(CultureInfo.InvariantCulture,
            $"The model was not fitted. The solver did not converge. Iterations: {stopped.Iterations}."),
        _ => "The result is empty.",
    });

    /// <summary>Whether both results hold equal cases. Two fitted models are equal only if they are the same object.</summary>
    public bool Equals(FitResult<TFit> other) => Equals(Value, other.Value);
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FitResult<TFit> other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode() => Value?.GetHashCode() ?? 0;
    /// <summary>Whether both results hold equal cases.</summary>
    public static bool operator ==(FitResult<TFit> left, FitResult<TFit> right) => left.Equals(right);
    /// <summary>Whether the results hold different cases.</summary>
    public static bool operator !=(FitResult<TFit> left, FitResult<TFit> right) => !left.Equals(right);

    internal FitStatus Status => Value switch
    {
        TFit => FitStatus.Success,
        MissingData => FitStatus.MissingData,
        RankDeficient => FitStatus.RankDeficient,
        Separated => FitStatus.Separated,
        _ => FitStatus.NotConverged,
    };

    // Passes a fit to the next step and returns any failure unchanged.
    internal FitResult<TNext> Then<TNext>(Func<TFit, FitResult<TNext>> next) where TNext : class => Value switch
    {
        TFit fit => next(fit),
        MissingData missing => missing,
        RankDeficient deficient => deficient,
        Separated separated => separated,
        NotConverged stopped => stopped,
        _ => default,
    };
}

/// <summary>The specification has missing inputs, so no model was fitted.</summary>
/// <param name="Observations">The missing inputs, by name and row.</param>
public sealed record MissingData(IReadOnlyList<MissingObservation> Observations);

/// <summary>The design has more columns than observations or failed a numerical rank check.</summary>
public sealed record RankDeficient
{
    /// <summary>Gets the first column that is a combination of the columns before it, apart from rounding.</summary>
    /// <remarks>
    /// <para>
    /// This is the first of <see cref="DesignRank.AliasedColumns"/> at the default tolerance. If it repeats the columns before
    /// it, remove it. A real predictor can also be refused, if its values or those of an earlier column are too close together
    /// for their size. An example is time stamps within a few milliseconds. Then subtract the first value from each. Beside a
    /// start time, use a duration instead of an end time.
    /// </para>
    /// <para>
    /// It is null for a design with more columns than observations, for one that only the solver refuses, for a count model,
    /// for the varying columns of a mixed model and for <see cref="GeneralizedLinearModel.FitEstimable"/>.
    /// </para>
    /// </remarks>
    public DesignColumn? AliasedColumn { get; init; }
}

/// <summary>A separating direction precludes a finite maximum, including a Poisson rate driven to zero.</summary>
/// <remarks>An observation that opposes the direction by no more than the possible rounding error counts as none.</remarks>
/// <param name="Iterations">The number of reweighting iterations before the solver found the direction.</param>
public sealed record Separated(int Iterations);

/// <summary>The iteration limit or numerical precision prevented a reliable fit.</summary>
/// <param name="Iterations">
/// The number of iterations before the solver stopped. A mixed model starts from a fixed-effects fit. If that fit
/// does not converge, this counts its iterations.
/// </param>
public sealed record NotConverged(int Iterations)
{
    /// <summary>
    /// Gets the projected gradient infinity norm in predictor-scaled coordinates where a mixed-model search stopped,
    /// or null if there was no such search.
    /// </summary>
    public double? ProjectedGradientNorm { get; init; }
}

/// <summary>The outcome of one refit in a bootstrap.</summary>
public enum FitStatus
{
    /// <summary>All coefficients have unique estimates. Residual degrees of freedom may be zero.</summary>
    Success,
    /// <summary>The specification has missing inputs.</summary>
    MissingData,
    /// <summary>The design has more columns than observations or failed the numerical rank check.</summary>
    RankDeficient,
    /// <summary>A separating direction precludes a finite maximum, including a Poisson rate driven to zero.</summary>
    Separated,
    /// <summary>The iteration limit or numerical precision prevented a reliable fit.</summary>
    NotConverged,
}
