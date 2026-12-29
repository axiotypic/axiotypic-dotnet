// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

public sealed partial class MixedModelFit
{
    private readonly Lazy<SmallSampleOutcome<KenwardRogerSummary>>? _kenwardRoger;
    private KenwardRogerInference? _kenwardRogerInference;

    internal SmallSampleOutcome<KenwardRogerSummary> KenwardRogerOutcome => _kenwardRoger?.Value
        ?? throw new InvalidOperationException("Kenward-Roger inference requires a Gaussian REML fit.");

    /// <summary>Gets the cached Kenward-Roger adjustment for a Gaussian REML fit.</summary>
    /// <remarks>
    /// <para>
    /// Use this adjustment when the uncertainty in the estimated variances matters for population effects.
    /// It changes their estimated covariance and the test reference distribution while keeping the fitted
    /// coefficients. It requires restricted maximum likelihood (REML).
    /// </para>
    /// <para>A singular fit has an adjustment too, and its tests say so in <see cref="KenwardRogerTTest.IsFitSingular"/> and
    /// <see cref="KenwardRogerFTest.IsFitSingular"/>.</para>
    /// <para>After a reload this needs a file that was saved with <c>includeKenwardRoger</c>.</para>
    /// <para>The calculation needs memory that grows with the square of the number of group effects, and works for at
    /// most 46,340 of them.</para>
    /// <para>See appendix A.1 of
    /// <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The fit has no adjustment or too many group effects, or its file was
    /// saved without the adjustment.</exception>
    public KenwardRogerInference KenwardRoger => LazyInitializer.EnsureInitialized(ref _kenwardRogerInference,
        () => new(this, KenwardRogerOutcome.GetOrThrow(KenwardRogerInference.Describe)));
}
