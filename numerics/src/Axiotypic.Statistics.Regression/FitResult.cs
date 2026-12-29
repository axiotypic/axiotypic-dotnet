// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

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
    public TFit GetFitOrThrow() => Value as TFit ?? throw new InvalidOperationException(FailureReason);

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

    /// <summary>Gets why there is no fit, or null if there is one.</summary>
    internal string? FailureReason => Value switch
    {
        TFit => null,
        MissingData missing => string.Create(CultureInfo.InvariantCulture,
            $"The model was not fitted. Missing input values: {missing.Observations.Count}."),
        RankDeficient { AliasedColumn: { } column } => $"The model was not fitted. Apart from rounding, the column " +
            $"'{MessageText.Describe(column.DisplayName)}' is zero, constant or a combination of the columns before it. If it repeats them, remove it. " +
            "If the values of this column or a column before it are close together for their size, such as time stamps, subtract " +
            "the first value from each. Beside a start time, use a duration instead of an end time.",
        RankDeficient => "The model was not fitted. The columns are linearly dependent, or too close to it for the solver, " +
            "or there are more columns than rows.",
        Separated separated => string.Create(CultureInfo.InvariantCulture,
            $"The model was not fitted. The likelihood has no finite maximum. Iterations: {separated.Iterations}."),
        NotConverged stopped => string.Create(CultureInfo.InvariantCulture,
            $"The model was not fitted. The solver did not converge. Iterations: {stopped.Iterations}."),
        _ => "The result is empty.",
    };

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
