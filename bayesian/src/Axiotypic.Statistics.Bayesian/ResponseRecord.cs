// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The likelihood that a fit used for one response, which goes into a file with the draws.</summary>
/// <param name="Name">The name of the response.</param>
/// <param name="Distribution">The name of its distribution, or null if the caller supplied the log likelihoods.</param>
/// <param name="Link">The link, only for a response that came from a <see cref="RegressionSpec"/>.</param>
/// <param name="Offset">The kind of offset in the regression.</param>
/// <remarks>It holds no expressions or data, so the draws do not keep the model alive.</remarks>
internal sealed record ResponseRecord(string Name, string? Distribution, Link? Link = null,
    OffsetKind Offset = OffsetKind.None)
{
    public static ResponseRecord From(ObservedFactor observed) =>
        new(observed.Name, observed.ScoresOnly ? null : observed.Distribution, observed.Regression?.Link,
            observed.Regression?.Offset ?? OffsetKind.None);
}
