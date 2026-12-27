// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Bayesian;

/// <summary>A joint prior on the correlation matrix shared by all groups of a varying block.</summary>
public sealed class CorrelationPrior
{
    private CorrelationPrior(double eta) => Eta = eta;

    /// <summary>Gets the shape in the LKJ density proportional to det(Ω) raised to η − 1.</summary>
    public double Eta { get; }

    /// <summary>Specifies the Lewandowski, Kurowicka and Joe (2009) distribution with positive shape.</summary>
    public static CorrelationPrior Lkj(double eta)
    {
        if (!double.IsFinite(eta) || eta <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(eta));
        }

        return new CorrelationPrior(eta);
    }
}

/// <summary>A correlation matrix and its lower Cholesky factor on the graph.</summary>
public sealed class CorrelationExpr
{
    internal CorrelationExpr(Expr[][] lower, Expr correlations) =>
        (Cholesky, Correlations) = (new CholeskyExpr(lower), correlations);

    /// <summary>Gets the lower Cholesky factor in local coefficient order.</summary>
    public CholeskyExpr Cholesky { get; }
    /// <summary>Gets the number of local coefficients.</summary>
    public int Order => Cholesky.Order;
    /// <summary>Gets the ordinary correlations in strict lower-triangle order, row by row.</summary>
    public Expr Correlations { get; }
}

/// <summary>The symbolic lower-triangular factor L of a correlation matrix L Lᵀ.</summary>
public sealed class CholeskyExpr
{
    private readonly Expr[][] _lower;

    internal CholeskyExpr(Expr[][] lower) => _lower = lower;

    /// <summary>Gets the number of rows and columns.</summary>
    public int Order => _lower.Length;

    /// <summary>Gets a zero-based entry, with zeros above the diagonal.</summary>
    public Expr this[int row, int column]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Order);
            ArgumentOutOfRangeException.ThrowIfNegative(column);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Order);
            return column > row ? Expr.Constant(0) : _lower[row][column];
        }
    }
}

public sealed partial class Model
{
    private void CheckCorrelation(string name, int order)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(order, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(order, 46340); // order * order must fit an Int32.
        CheckAvailable(name);
        CheckAvailable($"{name}.logits");
    }

    /// <summary>Declares a joint LKJ prior and records the ordinary pairwise correlations.</summary>
    /// <remarks>Coordinates are logits of (1 + partial correlation) / 2 in strict lower-triangle row order.</remarks>
    public CorrelationExpr CorrelationMatrix(string name, int order, CorrelationPrior prior)
    {
        ArgumentNullException.ThrowIfNull(prior);
        CheckCorrelation(name, order);

        // Lewandowski, Kurowicka and Joe (2009), doi:10.1016/j.jmva.2009.04.008.
        // The vine construction gives independent symmetric beta variables with column-dependent shape.
        var size = order * (order - 1) / 2;
        var shapes = new double[size];
        var constants = new double[size];
        for (var j = 0; j < order - 1; j++)
        {
            var alpha = prior.Eta + (0.5 * (order - j - 2));
            var normalizer = PartialCorrelation.LogNormalizer(alpha);
            for (var i = j + 1; i < order; i++)
            {
                var k = (i * (i - 1) / 2) + j;
                shapes[k] = alpha;
                constants[k] = normalizer;
            }
        }

        var t = Declare($"{name}.logits", new Dimension("partial", size), ParameterTransform.Identity);
        var partials = Expr.Unary(Operation.PartialCorrelation, t);
        var logResidualSquared = Expr.Unary(Operation.LogSechSquaredHalf, t);
        // The density in t includes the logit Jacobian exactly once.
        AddFactor(Functions.Sum(Expr.Constant(constants) + Expr.Constant(shapes) * logResidualSquared));

        // On the matrix itself the determinant is the product of the squared residuals.
        // Each partial contributes 1 / B(1/2, alpha), without the logit's extra factor of 1/2.
        var logConstant = constants.Sum(x => x + Math.Log(2));
        var density = logConstant + (prior.Eta - 1) * Functions.Sum(logResidualSquared);
        _priors.Add(new(density, PartialShapes: shapes, CorrelationName: name));

        var residuals = Functions.Exp(0.5 * logResidualSquared);
        var lower = new Expr[order][];
        var correlations = new Expr[size];
        var index = 0;
        for (var i = 0; i < order; i++)
        {
            lower[i] = new Expr[i + 1];
            Expr remaining = 1;
            for (var j = 0; j < i; j++)
            {
                lower[i][j] = remaining * Functions.Gather(partials, [index]);
                remaining *= Functions.Gather(residuals, [index]);
                var rho = lower[i][0] * lower[j][0];
                for (var k = 1; k <= j; k++)
                {
                    rho += lower[i][k] * lower[j][k];
                }

                correlations[index++] = rho;
            }

            lower[i][i] = remaining;
        }

        var packed = Deterministic(name, Pack(correlations), new Dimension("correlation", size));
        return new CorrelationExpr(lower, packed);
    }

    private static Expr Pack(ReadOnlySpan<Expr> entries)
    {
        if (entries.Length == 1)
        {
            return entries[0];
        }

        var split = entries.Length / 2;
        return new Expr(Operation.Concat, entries.Length, Pack(entries[..split]), Pack(entries[split..]));
    }
}

// A single partial correlation c = tanh(t / 2). Work with log sech(t / 2) even when c rounds to ±1.
internal static class PartialCorrelation
{
    internal static double LogSechHalf(double t)
    {
        var x = 0.5 * Math.Abs(t);
        if (x < 1)
        {
            // cosh(x) = 1 + 2 sinh²(x / 2). Keep the quadratic term near independence.
            var s = Math.Sinh(0.5 * x);
            return -CompiledModel.LogOnePlus(2 * s * s);
        }

        return (Math.Log(2) - x) - Math.Log(1 + Math.Exp(-2 * x));
    }

    // -log(2 B(1/2, alpha)). Recur once for small shapes and use the gamma ratio
    // asymptotic for large shapes. In between, sqrt(2a) f_{t(2a)}(0) = 1/B(1/2,a).
    internal static double LogNormalizer(double alpha)
    {
        if (alpha < 0.5)
        {
            return LogNormalizer(alpha + 1) + Math.Log(alpha) - Math.Log(alpha + 0.5);
        }

        if (alpha >= 1e8)
        {
            return (0.5 * (Math.Log(alpha) - Math.Log(Math.PI))) - Math.Log(2) - (0.125 / alpha);
        }

        var df = 2 * alpha;
        return Math.Log(0.5 * Math.Sqrt(df) * new StudentTDistribution(df).Density(0));
    }

    // Log density on |t| is concave. Its tangent at w bounds it from above and
    // gives an exponential proposal of rate alpha tanh(w/2). Reflect with equal probability.
    internal static double Sample(double alpha, IRandomSource rng)
    {
        var w = alpha < 1 ? 1 / alpha : Math.Sqrt(2 / alpha);
        var rate = alpha * Math.Tanh(0.5 * w);
        if (!double.IsFinite(w) || rate == 0)
        {
            throw new ArithmeticException("The LKJ shape requires logits outside the representable range.");
        }

        var peak = LogSechHalf(w);
        while (true)
        {
            var x = -Math.Log(1 - rng.NextDouble()) / rate;
            if (!double.IsFinite(x))
            {
                throw new ArithmeticException("The sampled partial-correlation logit overflowed.");
            }

            var logAcceptance = (2 * (alpha * (LogSechHalf(x) - peak))) + (rate * (x - w));
            if (Math.Log(1 - rng.NextDouble()) <= logAcceptance)
            {
                return rng.NextDouble() < 0.5 ? -x : x;
            }
        }
    }
}
