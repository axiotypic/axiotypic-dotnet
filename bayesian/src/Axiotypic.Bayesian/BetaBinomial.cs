// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian;

/// <summary>Independent counts of successes whose probability varies between rows with a beta distribution.</summary>
/// <remarks>
/// For n trials and shapes α and β the mean is n α / (α + β). The variance is that of a binomial count with the same
/// mean times (α + β + n) / (α + β + 1). To set the mean probability and the sum of the shapes, use
/// <see cref="FromMeanAndConcentration"/>.
/// </remarks>
public sealed class BetaBinomial : SuccessDistribution
{
    /// <summary>Specifies the two positive shapes, each common to all rows or with one value per row.</summary>
    /// <param name="alpha">The first shape α. Raising it raises the probability of success.</param>
    /// <param name="beta">The second shape β. Raising it lowers the probability of success.</param>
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

/// <summary>Checks shared by every distribution. They run before a name is reserved.</summary>
internal static class DistributionInputs
{
    internal static Expr Constant(double value, string parameter) => double.IsFinite(value)
        ? Expr.Constant(value)
        : throw new ArgumentOutOfRangeException(parameter);

    internal static void CheckPositive(Expr value, string parameter)
    {
        ArgumentNullException.ThrowIfNull(value, parameter);
        if (value.Operation == Operation.Constant && Array.Exists(value.Data!, x => x <= 0))
        {
            throw new ArgumentOutOfRangeException(parameter);
        }
    }

    internal static void Validate(object? owner, int count, Dimension? dimension, string parameter,
        params ReadOnlySpan<(string Name, Expr Value)> inputs)
    {
        var groups = dimension?.Groups;
        foreach (var (_, input) in inputs)
        {
            // A standalone likelihood has no declaring model. Its first nonconstant input sets the owner.
            owner ??= input.Owner;
            if (input.Owner is not null && input.Owner != owner)
            {
                throw new ArgumentException("The distribution refers to another model.", parameter);
            }

            if (input.Length != 1 && input.Length != count)
            {
                throw new ArgumentException("The distribution must match the number of values.", parameter);
            }

            if (input.GroupDimension?.Groups is { } inputGroups)
            {
                groups ??= inputGroups;
                if (!groups.SharesLevels(inputGroups))
                {
                    throw new ArgumentException(
                        "Use the same fitted group dimension for the parameter and its distribution.", parameter);
                }
            }
        }

        CheckOrder(dimension, parameter, inputs);
    }

    // The density pairs elements by position, so the same names in another order would pair the wrong ones. Arithmetic can
    // combine two orders in one input. That input has no order to compare with another input, but each of its orders must
    // still match a new parameter.
    private static void CheckOrder(Dimension? dimension, string parameter, ReadOnlySpan<(string Name, Expr Value)> inputs)
    {
        const string Fix = "Use the same order, or change the order of an input with Functions.Gather.";
        var hasLabels = dimension is { HasLabels: true };
        var vectors = 0;
        foreach (var (_, input) in inputs)
        {
            vectors += input.Length == 1 ? 0 : 1;
        }

        if (vectors == 0 || (vectors == 1 && !hasLabels))
        {
            return;
        }

        var found = new List<(string Name, ElementOrders Orders)>(vectors);
        foreach (var (name, input) in inputs)
        {
            // One value pairs with every element.
            if (input.Length == 1)
            {
                continue;
            }

            var orders = new ElementOrders(input);
            if (hasLabels && orders.Reorders(dimension!))
            {
                throw new ArgumentException(
                    $"The input '{name}' has the element names of the new parameter in another order. {Fix}", parameter);
            }

            foreach (var (other, earlier) in found)
            {
                if (orders.Reorders(earlier))
                {
                    throw new ArgumentException(
                        $"The inputs '{other}' and '{name}' have the same element names in different orders. {Fix}", parameter);
                }
            }

            found.Add((name, orders));
        }
    }
}
