// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Why a Gaussian mixed fit has no small-sample tests.</summary>
internal enum SmallSampleProblem
{
    /// <summary>A group covariance is near a rank boundary.</summary>
    Singular,
    /// <summary>The fit is too far from a maximum, or a variance is still falling to zero there.</summary>
    NotInterior,
    /// <summary>A penalized system or the information has no Cholesky factor.</summary>
    Indefinite,
    /// <summary>A step of the calculation left the range of a double.</summary>
    OutOfRange,
    /// <summary>The variance parameters cannot be told apart.</summary>
    Unidentified,
    /// <summary>The fitted values add up from terms that are far larger than the residuals.</summary>
    LostDigits,
}

/// <summary>The matrices that every small-sample test of a fit needs, or the reason why there are none.</summary>
/// <remarks>A file holds either one, so a loaded fit gives the same tests and the same errors.</remarks>
internal sealed class SmallSampleOutcome<T> where T : class
{
    private readonly Exception? _cause;

    public SmallSampleOutcome(T summary) => Summary = summary;

    public SmallSampleOutcome(SmallSampleProblem problem, Exception? cause = null) => (Problem, _cause) = (problem, cause);

    public T? Summary { get; }

    public SmallSampleProblem? Problem { get; }

    /// <summary>Gets the matrices, or throws an error with the given text for the problem.</summary>
    public T GetOrThrow(Func<SmallSampleProblem, string> describe) =>
        Summary ?? throw new InvalidOperationException(describe(Problem!.Value), _cause);
}
