// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Independent counts of successes whose probability varies between rows with a beta distribution.</summary>
/// <remarks>
/// For n trials and shapes α and β the mean is n α / (α + β). The variance is that of a binomial count with the same
/// mean times (α + β + n) / (α + β + 1). To set the mean probability m and the concentration k = α + β, pass m k and
/// (1 − m) k.
/// </remarks>
public sealed class BetaBinomial : CountDistribution
{
    /// <summary>Specifies the two positive shapes, each common to all rows or with one value per row.</summary>
    /// <param name="alpha">The first shape α. Raising it raises the probability of success.</param>
    /// <param name="beta">The second shape β. Raising it lowers the probability of success.</param>
    public BetaBinomial(Expr alpha, Expr beta)
    {
        DistributionInputs.CheckPositive(alpha, nameof(alpha));
        DistributionInputs.CheckPositive(beta, nameof(beta));
        Shapes = new BetaShapes(alpha, beta);
    }

    internal override string Name => "BetaBinomial";
    internal BetaShapes Shapes { get; }

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, ("alpha", Shapes.Alpha), ("beta", Shapes.Beta));

    internal Expr LogTerms(BinomialResponse counts)
    {
        // Successes, failures and the part of the log probability that depends on neither shape, each in row order.
        var rows = counts.Count;
        var data = new double[checked(3 * rows)];
        for (var i = 0; i < rows; i++)
        {
            data[i] = counts.Successes[i];
            data[rows + i] = counts.Trials[i] - counts.Successes[i];
            data[(2 * rows) + i] = BetaKernels.CountTerm(data[i], data[rows + i]);
        }

        return new Expr(Operation.BetaBinomial, rows, Shapes.Alpha, Shapes.Beta, data: data);
    }
}

/// <summary>The shapes of a beta distribution for each value of a block or row of a response.</summary>
internal sealed record BetaShapes(Expr Alpha, Expr Beta);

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

    internal static void Validate(object owner, int count, Dimension? dimension, string parameter,
        params ReadOnlySpan<(string Name, Expr Value)> inputs)
    {
        var groups = dimension?.Groups;
        foreach (var (_, input) in inputs)
        {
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

    // The density pairs elements by position, so the same names in another order would pair the wrong ones. This looks
    // only at vectors, because one value pairs with every element. It leaves arithmetic inside one input alone.
    private static void CheckOrder(Dimension? dimension, string parameter, ReadOnlySpan<(string Name, Expr Value)> inputs)
    {
        const string Fix = "Use the same order, or change the order of an input with Functions.Gather.";
        for (var i = 0; i < inputs.Length; i++)
        {
            var (name, input) = inputs[i];
            if (input.Length == 1)
            {
                continue;
            }

            if (dimension is { HasLabels: true } && input.HasOtherOrder(dimension))
            {
                throw new ArgumentException(
                    $"The input '{name}' has the element names of the new parameter in another order. {Fix}", parameter);
            }

            foreach (var (otherName, other) in inputs[..i])
            {
                if (other.Length != 1 && other.ElementDimensions().Exists(input.HasOtherOrder))
                {
                    throw new ArgumentException(
                        $"The inputs '{otherName}' and '{name}' have the same element names in different orders. {Fix}", parameter);
                }
            }
        }
    }
}
