// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Discriminates between populations sampled separately, with a common predictor design.</summary>
public static class RetrospectiveLogit
{
    /// <summary>Fits the partial and profiled extended likelihoods with class zero as reference.</summary>
    /// <param name="spec">One row per profile and one class per population. Include an intercept.</param>
    /// <param name="samplingFractions">Optional known inclusion probabilities by class, copied on entry.
    /// These calibrate population odds. Leave empty when only class sample sizes are known.</param>
    /// <param name="cancellationToken">Cancels the fit between profiles and iterations.</param>
    /// <remarks>In the extended Poisson model each observed profile has a free common log mean.
    /// Its score sets the row sum to the observed total. Substitution leaves the partial multinomial
    /// likelihood plus a constant. The intercept score then reproduces each class total.</remarks>
    /// <returns>Both likelihoods at their common maximum, or the failure of the partial fit.</returns>
    /// <exception cref="ArgumentException">The intercept is missing, the fractions are invalid or the dense
    /// workspace exceeds 256 MiB.</exception>
    public static FitResult<ProfileLikelihood> Fit(CategoricalResponseSpec spec,
        ReadOnlySpan<double> samplingFractions = default, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (CategoryDesign.FirstSlope(spec.Design) == 0)
            throw new ArgumentException("Include a class intercept to recover the class totals.", nameof(spec));
        if (!samplingFractions.IsEmpty && samplingFractions.Length != spec.Classes.LevelCount)
            throw new ArgumentException("Supply one sampling fraction per class.", nameof(samplingFractions));
        var fractions = samplingFractions.ToArray();
        foreach (var fraction in fractions)
            if (fraction is not (> 0 and <= 1))
                throw new ArgumentOutOfRangeException(nameof(samplingFractions), "Use sampling fractions in (0, 1].");

        var result = MultinomialLogit.Fit(spec, cancellationToken: cancellationToken);
        return result.Value switch
        {
            CategoryFit fit => new ProfileLikelihood(fit, fractions, cancellationToken),
            MissingData missing => missing,
            RankDeficient deficient => deficient,
            Separated separated => separated,
            NotConverged stopped => stopped,
            _ => throw new InvalidOperationException("Empty partial fit."),
        };
    }
}
