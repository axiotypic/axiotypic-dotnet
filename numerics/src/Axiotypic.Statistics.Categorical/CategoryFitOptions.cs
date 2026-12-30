// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Controls for a fit of class counts.</summary>
public sealed record CategoryFitOptions
{
    /// <summary>Default budget for the estimated simultaneous numerical buffers, in bytes.</summary>
    public const long DefaultMaxWorkspaceBytes = 256L * 1024 * 1024;

    /// <summary>Gets how the coefficients compare the classes. It does not change the fitted model.</summary>
    /// <remarks>
    /// <see cref="CodingOptions.Treatment"/> compares each class with the first. To choose another reference, use
    /// <c>CodingOptions.Treatment.With(classes, Coding.Treatment(key))</c>. <see cref="CodingOptions.Sum"/> compares each
    /// class with the average of the log probabilities, so that the coefficients of all classes add up to zero.
    /// </remarks>
    public CodingOptions Coding { get; init; } = CodingOptions.Treatment;

    /// <summary>Gets the limits on the iterations and the tolerances.</summary>
    /// <remarks>
    /// <see cref="CountFitOptions.Tolerance"/> limits the last change in the log odds of two classes in each profile. If those
    /// log odds are larger than one, it limits the change relative to them. With no rank tolerance the fit uses
    /// <see cref="DesignRank.DefaultTolerance"/>.
    /// </remarks>
    public CountFitOptions Counts { get; init; } = new();

    /// <summary>Gets the budget in bytes.</summary>
    public long MaxWorkspaceBytes { get; init; } = DefaultMaxWorkspaceBytes;

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Coding);
        ArgumentNullException.ThrowIfNull(Counts);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWorkspaceBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Counts.MaxIterations, nameof(Counts.MaxIterations));
        if (Counts.Tolerance is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(Counts.Tolerance));
        if (Counts.RankTolerance is not (null or (> 0 and < 1)))
            throw new ArgumentOutOfRangeException(nameof(Counts.RankTolerance));
    }
}
