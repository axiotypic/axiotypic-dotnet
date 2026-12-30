// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Different estimates fit the observations equally well.</summary>
/// <remarks>
/// For example, a mixture of two sources fits equally well after the two sources swap names. Compare the fits to see which
/// parameters differ. There may be others that the searches missed.
/// </remarks>
public sealed record SeveralBestFits
{
    internal SeveralBestFits(IReadOnlyList<BestFit> fits) => Fits = fits;

    /// <summary>Gets the different fits that the searches found, at least two.</summary>
    public IReadOnlyList<BestFit> Fits { get; }
}
