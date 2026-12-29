// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent counts of successes whose probability varies between rows with a beta distribution.</summary>
/// <remarks>
/// Each row gets its own success probability from a beta distribution. Given that probability, its count is
/// binomial. Trials in the same row share a probability, so a success suggests that other successes in that
/// row are more likely. For a single probability shared by all rows, use a <see cref="Beta"/> parameter and
/// a <see cref="Binomial"/> observation model.
/// <para>
/// For n trials and shapes α and β the mean is n α / (α + β). The variance is that of a binomial count with the same
/// mean times (α + β + n) / (α + β + 1). To set the mean probability and the sum of the shapes, use
/// <see cref="FromMeanAndConcentration"/>.
/// </para>
/// </remarks>
public sealed class BetaBinomial : SuccessDistribution
{
    /// <summary>Specifies the two positive shapes, each common to all rows or with one value per row.</summary>
    /// <param name="alpha">The first shape α. Increasing it alone raises the mean probability.</param>
    /// <param name="beta">The second shape β. Increasing it alone lowers the mean probability.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or a constant shape is not positive.
    /// </exception>
    public BetaBinomial(DistributionInput alpha, DistributionInput beta)
        : base(alpha.Named(nameof(alpha)), beta.Named(nameof(beta)))
    {
        DistributionInputs.CheckPositive(Inputs[0], nameof(alpha));
        DistributionInputs.CheckPositive(Inputs[1], nameof(beta));
        Probability = Inputs[0] / (Inputs[0] + Inputs[1]);
    }

    /// <summary>Specifies the mean probability of success and the sum of the two shapes.</summary>
    /// <param name="mean">The mean probability m, strictly between 0 and 1.</param>
    /// <param name="concentration">The positive concentration k. Larger values reduce variation in the probability.</param>
    /// <returns>A beta-binomial distribution with shapes m k and (1 − m) k. In n trials the mean count is n m.</returns>
    /// <remarks>
    /// Each input can be common to all rows or have one value per row. Supply trials with the response or outcome.
    /// <see cref="Beta.FromMeanAndConcentration"/> describes how the shapes use the log odds.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite, a constant is outside its range, or the constant inputs give a shape of zero.
    /// </exception>
    /// <exception cref="ArgumentException">The inputs cannot pair by length, model or group dimension.</exception>
    public static BetaBinomial FromMeanAndConcentration(DistributionInput mean, DistributionInput concentration) =>
        new(mean.Named(nameof(mean)), concentration.Named(nameof(concentration)));

    private BetaBinomial((string Name, Expr Value) mean, (string Name, Expr Value) concentration)
        : base(BetaShapes.FromMeanAndConcentration(mean.Value, concentration.Value), mean, concentration)
    {
        Probability = Inputs[0] / (Inputs[0] + Inputs[1]);
    }

    internal override string Name => "BetaBinomial";
    internal override Expr Probability { get; }
    internal override string InputName => "shape";

    internal override Expr LogTerms(BinomialResponse counts) =>
        LogTerms(Inputs[0], Inputs[1], counts.Successes, counts.Trials);

    internal static Expr LogTerms(Expr alpha, Expr beta, ReadOnlySpan<int> successes, ReadOnlySpan<int> trials)
    {
        // Successes, failures and the part of the log probability that depends on neither shape, each in row order.
        var rows = trials.Length;
        var data = new double[checked(3 * rows)];
        for (var i = 0; i < rows; i++)
        {
            data[i] = successes[i];
            data[rows + i] = trials[i] - successes[i];
            data[(2 * rows) + i] = BetaKernels.CountTerm(data[i], data[rows + i]);
        }

        return new Expr(Operation.BetaBinomial, rows, alpha, beta, data: data);
    }

    internal override bool Accepts(ReadOnlySpan<double> inputs) =>
        inputs[0] > 0 && inputs[1] > 0 && double.IsFinite(inputs[0] + inputs[1]);

    internal override int Draw(ReadOnlySpan<double> inputs, int trials, IRandomSource rng) =>
        Draw(inputs[0], inputs[1], trials, rng);

    internal static int Draw(double alpha, double beta, int trials, IRandomSource rng)
    {
        if (trials == 0)
        {
            return 0;
        }

        // The smallest open uniform is 2^-53, so |log(U)| < 37. If both log(U) / shape terms
        // can overflow, their difference can be NaN. Draw the first trial from the mean and
        // condition on it. One of the two posterior shapes is then at least one.
        const double SmallShape = 37 / double.MaxValue;
        var first = 0;
        if (alpha < SmallShape && beta < SmallShape)
        {
            first = rng.NextBinomial(1, alpha / (alpha + beta));
            if (trials == 1)
            {
                return first;
            }

            alpha += first;
            beta += 1 - first;
            trials--;
        }

        return first + rng.NextBinomial(trials, VariableDraws.Logistic(rng.NextBetaLogit(alpha, beta)));
    }
}
