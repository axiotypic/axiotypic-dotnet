// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Causal;

/// <summary>
/// A linear model of a graph. Each variable is the sum of its parents, each times the coefficient of its arrow, and of
/// a disturbance of its own. The covariances that this implies give the coefficients of any regression in the
/// population, with no simulation.
/// </summary>
/// <remarks>
/// The coefficients and the variances of the disturbances are whole numbers. All sums, products and determinants are
/// then whole numbers too, so each comparison is exact.
/// </remarks>
internal sealed class LinearOracle
{
    // Distinct primes make it unlikely that two different sums of products are equal by accident.
    private static readonly int[] s_primes =
    [
        2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67, 71, 73, 79, 83, 89, 97, 101, 103, 107,
        109, 113, 127, 131, 137, 139, 149, 151, 157, 163, 167, 173,
    ];

    private readonly BigInteger[][] _effects;
    private readonly BigInteger[][] _covariances;

    /// <summary>
    /// Creates a model with a coefficient for each arrow and a positive variance for the disturbance of each variable.
    /// </summary>
    public LinearOracle(GraphRecord graph, IReadOnlyList<int> coefficients, IReadOnlyList<int> variances)
    {
        var count = graph.Variables.Count;
        Assert.Equal(graph.Arrows.Count, coefficients.Count);
        Assert.Equal(count, variances.Count);
        Assert.All(variances, variance => Assert.True(variance > 0));

        var effects = Zeros(count, count);
        var isDone = new bool[count];

        for (var variable = 0; variable < count; variable++)
        {
            AddEffectsOn(variable);
        }

        _effects = effects;
        _covariances = Zeros(count, count);

        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < count; j++)
            {
                for (var source = 0; source < count; source++)
                {
                    _covariances[i][j] += variances[source] * effects[source][i] * effects[source][j];
                }
            }
        }

        // The effect of any variable on this one goes through the parents of this one.
        void AddEffectsOn(int variable)
        {
            if (isDone[variable])
            {
                return;
            }

            // A second visit before this calculation finishes means a cycle in the test data.
            Assert.True(effects[variable][variable].IsZero, "The graph has a directed cycle.");
            effects[variable][variable] = 1;

            for (var arrow = 0; arrow < coefficients.Count; arrow++)
            {
                if (graph.IndexOf(graph.Arrows[arrow].To) != variable)
                {
                    continue;
                }

                var parent = graph.IndexOf(graph.Arrows[arrow].From);
                AddEffectsOn(parent);

                for (var source = 0; source < count; source++)
                {
                    effects[source][variable] += effects[source][parent] * coefficients[arrow];
                }
            }

            isDone[variable] = true;
        }
    }

    /// <summary>
    /// Creates three models of a graph of up to eight variables. All coefficients are positive in the first. The others
    /// mix the signs.
    /// </summary>
    public static IReadOnlyList<LinearOracle> Choices(GraphRecord graph)
    {
        return [.. Enumerable.Range(0, 3).Select(choice => new LinearOracle(
            graph,
            [.. graph.Arrows.Select((_, i) => s_primes[i + (4 * choice)] * (((i + 1) * choice) % 3 == 1 ? -1 : 1))],
            [.. graph.Variables.Select((_, i) => 1 + ((i + choice) % 4))]))];
    }

    /// <summary>
    /// Gets the sum, over the directed paths from the treatment to the outcome, of the products of their coefficients.
    /// </summary>
    public BigInteger TotalEffect(int treatment, int outcome)
    {
        return _effects[treatment][outcome];
    }

    /// <summary>
    /// Gets the coefficient of the treatment in a regression of the outcome on the treatment and a set, as a fraction
    /// with a positive denominator. The set must hold neither of them.
    /// </summary>
    public (BigInteger Numerator, BigInteger Denominator) Coefficient(int treatment, int outcome, int set)
    {
        var rest = WithoutSet(treatment, outcome, set);
        return (rest.Covariance, rest.Treatment);
    }

    /// <summary>
    /// Gets the large-sample variance of the least-squares estimate of <see cref="Coefficient"/>, times the number of
    /// rows, as a fraction with a positive denominator. The set must be valid for the total effect.
    /// </summary>
    /// <remarks>
    /// This is the variance of the outcome given the treatment and the set, over the variance of the treatment given the
    /// set. See proposition 3.1 of Henckel, Perković and Maathuis, https://arxiv.org/abs/1907.02435v2.
    /// </remarks>
    public (BigInteger Numerator, BigInteger Denominator) CoefficientVariance(int treatment, int outcome, int set)
    {
        // Let t, y and c be the variances and the covariance given the set. The variance of the outcome given the
        // treatment too is y - c * c / t. Dividing by t gives (y * t - c * c) / (t * t), where a common factor cancels.
        var (t, y, c) = WithoutSet(treatment, outcome, set);
        return ((y * t) - (c * c), t * t);
    }

    /// <summary>Says whether <see cref="Coefficient"/> equals <see cref="TotalEffect"/>.</summary>
    public bool GivesTotalEffect(int treatment, int outcome, int set)
    {
        var (numerator, denominator) = Coefficient(treatment, outcome, set);
        return numerator == TotalEffect(treatment, outcome) * denominator;
    }

    /// <summary>Checks the sum of the products of the two regression coefficients, using exact fractions.</summary>
    public bool GivesFrontDoorEffect(int treatment, int outcome, int set)
    {
        var numerator = BigInteger.Zero;
        var denominator = BigInteger.One;
        foreach (var member in GraphRecord.Members(set))
        {
            var (a, b) = Coefficient(treatment, member, 0);
            var (c, d) = Coefficient(member, outcome, (set & ~(1 << member)) | (1 << treatment));
            numerator = numerator * b * d + a * c * denominator;
            denominator *= b * d;
        }

        return numerator == TotalEffect(treatment, outcome) * denominator;
    }

    /// <summary>
    /// Gets the variances of the treatment and the outcome given a set, and their covariance given it, all times the
    /// determinant of the covariances of the set.
    /// </summary>
    private (BigInteger Treatment, BigInteger Outcome, BigInteger Covariance) WithoutSet(int treatment, int outcome, int set)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(treatment, outcome);
        ArgumentOutOfRangeException.ThrowIfNotEqual(set & ((1 << treatment) | (1 << outcome)), 0);

        // Eliminating the set from the covariances leaves two rows, for the treatment and the outcome.
        int[] variables = [.. GraphRecord.Members(set), treatment, outcome];
        var count = variables.Length;
        var last = count - 2;
        var rest = Zeros(count, count);

        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < count; j++)
            {
                rest[i][j] = _covariances[variables[i]][variables[j]];
            }
        }

        // Bareiss (1968) shows that each division leaves no remainder. https://doi.org/10.1090/S0025-5718-1968-0226829-0
        // The pivots are determinants of covariance matrices. They are positive, because each disturbance has a variance.
        var previous = BigInteger.One;

        for (var pivot = 0; pivot < last; pivot++)
        {
            for (var i = pivot + 1; i < count; i++)
            {
                for (var j = pivot + 1; j < count; j++)
                {
                    rest[i][j] = ((rest[i][j] * rest[pivot][pivot]) - (rest[i][pivot] * rest[pivot][j])) / previous;
                }
            }

            previous = rest[pivot][pivot];
        }

        return (rest[last][last], rest[last + 1][last + 1], rest[last][last + 1]);
    }

    private static BigInteger[][] Zeros(int rows, int columns)
    {
        return [.. Enumerable.Range(0, rows).Select(_ => new BigInteger[columns])];
    }
}
