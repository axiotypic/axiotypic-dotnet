// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Maximum likelihood estimates, or the reason why the search found no single best fit.</summary>
/// <remarks>
/// Match the cases to handle each reason, or call <see cref="GetFitOrThrow"/> when a failure is unexpected.
/// In F#, match <c>result.Value</c> with type tests such as <c>:? FlatLikelihood</c>. Include a fallback for the empty case of
/// a default value.
/// </remarks>
public union BestFitResult(BestFit, FlatLikelihood, SeveralBestFits, SearchStopped) : IEquatable<BestFitResult>
{
    /// <summary>Returns the best fit, or throws an exception that gives the reason for the failure.</summary>
    /// <exception cref="InvalidOperationException">There is no single best fit.</exception>
    public BestFit GetFitOrThrow() => Value as BestFit ?? throw new InvalidOperationException(Value switch
    {
        FlatLikelihood { Parameter: { } name } =>
            $"There is no best fit. The observations do not settle '{name}'. Remove it, or give it a prior and sample the model.",
        FlatLikelihood => "There is no best fit. Some parameters can change together while the log likelihood stays the same. " +
            "Remove one, or give them priors and sample the model.",
        SeveralBestFits several => $"There is no single best fit. The searches found {several.Fits.Count} that are equally good.",
        SearchStopped => "No search ended at a point that is clearly the best fit. Perhaps the log likelihood has no highest value. " +
            "Otherwise, supply other starting points, or convert the data to units that give values between about 0.1 and 10.",
        _ => "The result is empty.",
    });

    /// <summary>Whether both results hold equal cases. Two best fits are equal only if they are the same object.</summary>
    public bool Equals(BestFitResult other) => Equals(Value, other.Value);
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is BestFitResult other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode() => Value?.GetHashCode() ?? 0;
    /// <summary>Whether both results hold equal cases.</summary>
    public static bool operator ==(BestFitResult left, BestFitResult right) => left.Equals(right);
    /// <summary>Whether the results hold different cases.</summary>
    public static bool operator !=(BestFitResult left, BestFitResult right) => !left.Equals(right);
}
