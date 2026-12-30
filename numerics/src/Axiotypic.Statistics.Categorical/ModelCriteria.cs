// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Numbers that rank candidate models of one table.</summary>
/// <remarks>
/// <para>
/// Compare numbers only between fits with the same counts, support, sampling plan and offsets. For
/// <see cref="RSquared"/> and <see cref="AdjustedRSquared"/>, also use the same smallest model. For <see cref="Cp"/>, also use
/// the same largest model and the same estimator.
/// </para>
/// <para>
/// None of these numbers is a test. A p-value or an interval from a model that they selected does not allow for the search, so it
/// is too optimistic.
/// </para>
/// </remarks>
public sealed class ModelCriteria
{
    private ModelCriteria(TableFit fit, TableFit smallest, TableFit? largest, DispersionEstimator? estimator)
    {
        (Fit, Smallest, Largest, Estimator) = (fit, smallest, largest, estimator);
        Aic = (-2 * fit.LogLikelihood) + (2.0 * fit.ParameterCount);
        AicFromSaturated = fit.Deviance - (2.0 * fit.DegreesOfFreedom);
        RSquared = AdjustedRSquared = Dispersion = Cp = double.NaN;

        var explained = TableComparison.LikelihoodRatio(smallest, fit);
        if (!FitsExactly(smallest, smallest.Deviance))
        {
            RSquared = explained / smallest.Deviance;
            if (fit.DegreesOfFreedom > 0)
            {
                AdjustedRSquared = 1 - (fit.Deviance / fit.DegreesOfFreedom
                    / (smallest.Deviance / smallest.DegreesOfFreedom));
            }
        }

        if (largest is null)
            return;

        TableComparison.LikelihoodRatio(fit, largest);
        var distance = estimator == DispersionEstimator.Pearson
            ? TensorPrimitives.SumOfSquares(largest.Poisson.PearsonResiduals) : largest.Deviance;
        if (!FitsExactly(largest, distance))
        {
            Dispersion = distance / largest.DegreesOfFreedom;
            Cp = (fit.Deviance / Dispersion) - fit.DegreesOfFreedom + fit.Rank;
        }
    }

    /// <summary>Gets the fit that these numbers describe.</summary>
    public TableFit Fit { get; }

    /// <summary>Gets the fit that <see cref="RSquared"/> and <see cref="AdjustedRSquared"/> start from.</summary>
    public TableFit Smallest { get; }

    /// <summary>Gets the fit that gave the dispersion, or null if there was none.</summary>
    public TableFit? Largest { get; }

    /// <summary>Gets how <see cref="Largest"/> gave the dispersion, or null if there was no such fit.</summary>
    public DispersionEstimator? Estimator { get; }

    /// <summary>Gets Akaike's information criterion. A smaller number is better.</summary>
    /// <remarks>
    /// This is minus twice the log likelihood plus twice <see cref="TableFit.ParameterCount"/>. Both terms follow the sampling
    /// plan, and the log likelihood includes its constants. Only differences between models of one table have a meaning. See
    /// <see href="https://doi.org/10.1109/TAC.1974.1100705">Akaike (1974)</see>.
    /// </remarks>
    public double Aic { get; }

    /// <summary>Gets the AIC less that of the saturated model, which has one parameter for each active cell.</summary>
    /// <remarks>
    /// This is the deviance less twice the residual degrees of freedom. It ranks models as <see cref="Aic"/> does and does not
    /// depend on the sampling plan. A negative number means that this model is better than the saturated one. It is A − q in
    /// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>.
    /// </remarks>
    public double AicFromSaturated { get; }

    /// <summary>Gets the share of the smallest model's deviance that this model removes, from 0 to 1.</summary>
    /// <remarks>It never decreases when a model gets another term. It is NaN if the smallest model fits the table exactly.
    /// </remarks>
    public double RSquared { get; }

    /// <summary>Gets <see cref="RSquared"/> with each deviance divided by its degrees of freedom. A larger number is better.</summary>
    /// <remarks>
    /// It is negative if this model has a larger deviance for each degree of freedom than the smallest one. It is NaN if this
    /// model is saturated, or if the smallest model fits the table exactly.
    /// </remarks>
    public double AdjustedRSquared { get; }

    /// <summary>Gets the dispersion that the largest model gives, or NaN.</summary>
    /// <remarks>It is NaN if there was no largest model, or if that model is saturated or fits the table exactly.</remarks>
    public double Dispersion { get; }

    /// <summary>Gets Mallows's Cₚ, or NaN if <see cref="Dispersion"/> is NaN. A smaller number is better.</summary>
    /// <remarks>
    /// This is the deviance divided by the dispersion, less the number of active cells, plus twice <see cref="TableFit.Rank"/>.
    /// It is near the rank if the model leaves out nothing important. With a dispersion of one it would rank models as
    /// <see cref="Aic"/> does. A larger dispersion favors smaller models. See
    /// <see href="https://doi.org/10.1080/00401706.1973.10489103">Mallows (1973)</see>.
    /// </remarks>
    public double Cp { get; }

    /// <summary>Compares a fit with the smallest model of interest. It gives no Cₚ.</summary>
    /// <param name="fit">The fit to describe.</param>
    /// <param name="smallest">A fit of a model that every candidate contains. It is often the model of independence.</param>
    /// <returns>The criteria. <see cref="Dispersion"/> and <see cref="Cp"/> are NaN.</returns>
    /// <exception cref="ArgumentException">The fits do not describe the same experiment, or the fit does not contain the smallest
    /// model.</exception>
    /// <exception cref="InvalidOperationException">A larger model fits worse than a smaller one by more than rounding explains. A
    /// fit with a large tolerance can cause that.</exception>
    public static ModelCriteria From(TableFit fit, TableFit smallest)
    {
        CheckSmallest(fit, smallest);
        return new ModelCriteria(fit, smallest, null, null);
    }

    /// <summary>Compares a fit with the smallest and the largest model of interest.</summary>
    /// <param name="fit">The fit to describe.</param>
    /// <param name="smallest">A fit of a model that every candidate contains. It is often the model of independence.</param>
    /// <param name="largest">A fit of a model that contains every candidate and has residual degrees of freedom.</param>
    /// <param name="estimator">How the largest model gives the dispersion.</param>
    /// <returns>The criteria.</returns>
    /// <remarks>The method does not fit a model. The fit can also be the smallest or the largest model.</remarks>
    /// <exception cref="ArgumentException">The fits do not describe the same experiment, or one of them does not contain the smaller
    /// one.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The estimator is not defined.</exception>
    /// <exception cref="InvalidOperationException">A larger model fits worse than a smaller one by more than rounding explains. A
    /// fit with a large tolerance can cause that.</exception>
    public static ModelCriteria From(TableFit fit, TableFit smallest, TableFit largest, DispersionEstimator estimator)
    {
        CheckSmallest(fit, smallest);
        ArgumentNullException.ThrowIfNull(largest);
        if (!Enum.IsDefined(estimator))
            throw new ArgumentOutOfRangeException(nameof(estimator), estimator, "Expected a defined estimator.");

        TableComparison.CheckExperiment(largest, fit, nameof(largest));
        if (!TableComparison.Contains(largest, fit))
            throw new ArgumentException("The largest model does not contain the fit.", nameof(largest));

        return new ModelCriteria(fit, smallest, largest, estimator);
    }

    private static void CheckSmallest(TableFit fit, TableFit smallest)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(smallest);
        TableComparison.CheckExperiment(smallest, fit, nameof(smallest));
        if (!TableComparison.Contains(fit, smallest))
            throw new ArgumentException("The fit does not contain the smallest model.", nameof(smallest));
    }

    // If a model gives the counts exactly, only rounding is left. In 35,000 random tables with counts of up to 1.7e9, that was
    // at most 1.3e-18.
    private static bool FitsExactly(TableFit fit, double distance) => fit.DegreesOfFreedom == 0 || !(distance > 1e-14);
}
