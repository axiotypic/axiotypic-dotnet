// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Refuses a log probability above zero in terms that the caller supplied.</summary>
/// <remarks>
/// The terms pass through a node of the graph with this check. A total can hide a positive term, so every calculation that
/// reads the rows must check each of them.
/// </remarks>
/// <param name="name">The name of the response, or of the distribution if there is no response yet.</param>
/// <param name="rows">The position of each term among the declared rows, or null if the terms are all of the rows.</param>
internal sealed class LogProbabilityCheck(string name, int[]? rows = null)
{
    /// <summary>The largest term that rounding can explain. It changes the likelihood of a row by one part in a million.</summary>
    /// <remarks>
    /// The logarithm of a gamma function near 10⁷ has a rounding error of up to about 10⁻⁸, and a formula adds several.
    /// </remarks>
    internal const double Tolerance = 1e-6;

    /// <summary>Returns the terms with a check of every row that a calculation reads.</summary>
    /// <remarks>
    /// Terms without a parameter have the same values everywhere, so this refuses them at once. Call it before the model
    /// changes.
    /// </remarks>
    /// <exception cref="ArgumentException">A term without a parameter is too large.</exception>
    internal static Expr Apply(string name, Expr terms, string? parameter)
    {
        var check = new LogProbabilityCheck(name);
        if (terms.Owner is null && check.FindError(CompiledModel.EvaluateConstant(terms)) is { } error)
        {
            throw new ArgumentException(error, parameter);
        }

        return new Expr(Operation.LogProbability, terms.Length, terms, dimension: terms.GroupDimension) { Check = check };
    }

    internal LogProbabilityCheck SelectRows(int[] elements) =>
        new(name, rows is null ? elements : SelectedRows.Take(rows, elements));

    /// <summary>Throws if a term is above zero by more than rounding can explain.</summary>
    /// <param name="terms">Consecutive terms.</param>
    /// <param name="first">The position of the first of them.</param>
    internal void Verify(ReadOnlySpan<double> terms, int first)
    {
        if (FindError(terms, first) is { } error)
        {
            throw new ArithmeticException(error);
        }
    }

    /// <summary>Describes the first term that is too large, or returns null.</summary>
    internal string? FindError(ReadOnlySpan<double> terms, int first = 0)
    {
        // The maximum is NaN if any term is, and the comparison is then false.
        if (TensorPrimitives.Max(terms) <= Tolerance)
        {
            return null;
        }

        for (var i = 0; i < terms.Length; i++)
        {
            // Plus infinity is an overflow. The caller treats it like any other value that is not finite.
            if (terms[i] > Tolerance && double.IsFinite(terms[i]))
            {
                var row = rows is null ? first + i : rows[first + i];
                return string.Create(CultureInfo.InvariantCulture, $"The log probability of row {row} of '{name}' is " +
                    $"{terms[i]:R}. The limit is {Tolerance:R}, which allows for rounding. A probability is at most one, so its " +
                    $"logarithm cannot be above zero. Supply the logarithm of the probability, with every constant. An " +
                    $"expression that subtracts large numbers can also cause this by rounding.");
            }
        }

        return null;
    }
}
