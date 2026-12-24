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

    /// <summary>Returns the log probability of each count as an expression, with every constant.</summary>
    /// <remarks>
    /// Use this to build a density of your own, for example of counts that can come from one of two distributions. These
    /// are the terms that <c>Observe</c> adds up. This method adds nothing to a model. Pass a scalar result to
    /// <see cref="Model.AddLogDensity"/>. A single count can also have shapes with many values. The result then has the log
    /// probability of that count for each of them.
    /// </remarks>
    /// <param name="counts">One or more counts. Their number must match the shapes, unless one of the two is single.</param>
    /// <returns>One log probability for each count, or for each value of the shapes if there is one count.</returns>
    /// <exception cref="ArgumentException">A count is missing, or the number of counts does not match.</exception>
    public Expr LogProbability(BinomialResponse counts) => LogTerms(CountsFor(counts, Shapes.Alpha, Shapes.Beta));

    internal override string Name => "BetaBinomial";
    internal BetaShapes Shapes { get; }

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, Shapes.Alpha, Shapes.Beta);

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

        return new Expr(Operation.BetaBinomial, rows, Shapes.Alpha, Shapes.Beta, data: data,
            dimension: DistributionInputs.GroupsOf(rows, Shapes.Alpha, Shapes.Beta));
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

    /// <summary>Returns the number of terms that observed values and inputs give, where one of either can repeat.</summary>
    internal static int Rows(int observed, string parameter, params ReadOnlySpan<Expr> inputs)
    {
        var rows = observed;
        object? owner = null;
        foreach (var input in inputs)
        {
            owner ??= input.Owner;
            if (observed == 1)
            {
                rows = Math.Max(rows, input.Length);
            }
        }

        // Without a parameter there is no model to compare with.
        Validate(owner ?? inputs[0], rows, null, parameter, inputs);
        return rows;
    }

    /// <summary>Returns the groups that the inputs have one value for, or null, as elementwise arithmetic does.</summary>
    internal static Dimension? GroupsOf(int rows, params ReadOnlySpan<Expr> inputs)
    {
        foreach (var input in inputs)
        {
            if (input.GroupDimension is { } dimension && dimension.Length == rows)
            {
                return dimension;
            }
        }

        return null;
    }

    internal static void Validate(object owner, int count, Dimension? dimension, string parameter,
        params ReadOnlySpan<Expr> inputs)
    {
        var groups = dimension?.Groups;
        foreach (var input in inputs)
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
    }
}
