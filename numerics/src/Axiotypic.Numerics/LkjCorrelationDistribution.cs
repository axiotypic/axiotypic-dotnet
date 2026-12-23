// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// The distribution of Lewandowski, Kurowicka and Joe (2009) for a correlation matrix. Its density is proportional to
/// the determinant raised to the power η − 1. Each instance is immutable, so it can be shared between threads.
/// </summary>
/// <remarks>
/// <para>With η = 1 every correlation matrix is equally likely. A larger η favors weaker correlations.</para>
/// <para>
/// The paper is at https://doi.org/10.1016/j.jmva.2009.04.008. Its vine construction makes the partial correlations
/// independent, and (1 + c) / 2 has a symmetric beta distribution whose shape depends on the column of c.
/// </para>
/// </remarks>
public sealed class LkjCorrelationDistribution
{
    // The largest order whose square fits an Int32.
    private const int LargestOrder = 46_340;

    // For each column, the shape of its partial correlations and the part of their log density without coordinates.
    private readonly double[] _shapes;
    private readonly double[] _constants;
    private readonly double _factorConstant;

    /// <summary>Initializes the distribution of a correlation matrix.</summary>
    /// <param name="order">The number of rows and columns, from 2 to 46,340.</param>
    /// <param name="eta">The shape η, which is positive and finite.</param>
    /// <exception cref="ArgumentOutOfRangeException">The order or the shape is out of range.</exception>
    public LkjCorrelationDistribution(int order, double eta)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(order, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(order, LargestOrder);
        if (!(eta > 0.0 && double.IsFinite(eta)))
        {
            throw new ArgumentOutOfRangeException(nameof(eta), eta, "The value must be positive and finite.");
        }

        Order = order;
        Eta = eta;
        _shapes = new double[order - 1];
        _constants = new double[order - 1];
        for (var j = 0; j < order - 1; j++)
        {
            var shape = eta + (0.5 * (order - 2 - j));
            var logBeta = LogBetaHalf(shape);
            _shapes[j] = shape;
            _constants[j] = -Math.Log(2.0) - logBeta;
            _factorConstant -= (order - 1 - j) * logBeta;
        }
    }

    /// <summary>Gets the number of rows and columns of the correlation matrix.</summary>
    public int Order { get; }

    /// <summary>Gets the shape η.</summary>
    public double Eta { get; }

    /// <summary>Gets the normalized log density of a lower Cholesky factor.</summary>
    /// <remarks>
    /// The density is with respect to the entries below the diagonal, which determine the others. It includes the
    /// change of variables from the correlations. A value below the range of a double gives negative infinity.
    /// </remarks>
    /// <param name="lower">A lower triangular matrix of this order with a positive diagonal and rows of unit length,
    /// to within 1e-12 or the order times 2⁻⁵¹, whichever is larger.</param>
    /// <exception cref="NumericsArgumentException">The matrix has another order, or is not the factor of a correlation
    /// matrix.</exception>
    public double LogDensityOfFactor(ReadOnlyTensorSpan<double> lower)
    {
        CheckOrder(lower, nameof(lower));
        CorrelationCholesky.CheckFactor(lower, Order);

        var sum = _factorConstant;
        for (var i = 1; i < Order; i++)
        {
            var squares = 0.0;
            for (var j = 0; j < i; j++)
            {
                squares += lower[i, j] * lower[i, j];
            }

            // A diagonal entry near one has lost the digits of its logarithm, but the rest of the row keeps them.
            var logDiagonal = squares < 0.5
                ? 0.5 * GammaFunctions.LogOnePlus(-squares)
                : Math.Log(lower[i, i]);

            // The power is q - 3 - i + 2 η. Twice a huge shape would overflow before the product.
            sum += ((Order - 3 - i) * logDiagonal) + (2.0 * (Eta * logDiagonal));
        }

        return sum;
    }

    /// <summary>
    /// Gets the normalized log density of the coordinates that <see cref="CorrelationCholesky"/> defines.
    /// </summary>
    /// <remarks>
    /// It includes the whole change of variables, so do not add a Jacobian or the density of the factor to it. A value
    /// below the range of a double gives negative infinity.
    /// </remarks>
    /// <param name="t">Exactly q(q − 1)/2 finite coordinates.</param>
    /// <exception cref="NumericsArgumentException">The number of coordinates is wrong, or one is not finite.</exception>
    public double LogDensityOfCoordinates(ReadOnlySpan<double> t)
    {
        if (t.Length != CoordinateCount)
        {
            throw new NumericsArgumentException(
                $"Expected {CoordinateCount} coordinates for a matrix of order {Order}.", nameof(t));
        }

        if (!VectorKernels.AllFinite(t))
        {
            throw new NumericsArgumentException("All coordinates must be finite.", nameof(t));
        }

        var sum = 0.0;
        var k = 0;
        for (var i = 1; i < Order; i++)
        {
            for (var j = 0; j < i; j++)
            {
                sum += (2.0 * (_shapes[j] * LogSech(0.5 * t[k++]))) + _constants[j];
            }
        }

        return sum;
    }

    /// <summary>Draws a correlation matrix and writes its lower Cholesky factor, with zeros above the diagonal.</summary>
    /// <remarks>
    /// Entries below the diagonal take their random values row by row. A shape η far below one often gives a matrix so
    /// close to singular that double precision can't hold its factor. The draw then throws, because replacing it would
    /// change the distribution. The random source has moved on, and the destination is unchanged.
    /// </remarks>
    /// <param name="rng">The random source, which belongs to the caller.</param>
    /// <param name="destination">A destination of this order, which can have padding or be transposed. Its elements must
    /// be distinct.</param>
    /// <exception cref="NumericsArgumentException">The destination has another shape, or its elements are not distinct.
    /// </exception>
    /// <exception cref="ArithmeticException">A diagonal entry is too close to zero for double precision.</exception>
    public void SampleFactor(IRandomSource rng, TensorSpan<double> destination)
    {
        ArgumentNullException.ThrowIfNull(rng);
        MatrixOutput.Validate(destination, Order, Order);

        // Keep the coordinates, so that a factor out of range is found before anything is written.
        Span<double> t = CoordinateCount <= 128 ? stackalloc double[CoordinateCount] : new double[CoordinateCount];
        var k = 0;
        for (var i = 1; i < Order; i++)
        {
            for (var j = 0; j < i; j++)
            {
                // The log odds of a beta variable are the difference of the logarithms of two gamma variables. They stay
                // finite where the beta variable rounds to 0 or 1.
                var first = SampleLogGamma(rng, _shapes[j]);
                t[k++] = first - SampleLogGamma(rng, _shapes[j]);
            }
        }

        CorrelationCholesky.Write(t, destination);
    }

    private int CoordinateCount => Order * (Order - 1) / 2;

    /// <summary>Gets the natural logarithm of the beta function <c>B(1/2, α)</c> for any positive finite shape.</summary>
    /// <remarks>
    /// Stirling's formula turns the ratio of gamma functions into small terms, so a large shape loses no digits.
    /// </remarks>
    internal static double LogBetaHalf(double shape)
    {
        if (shape < 0.5)
        {
            // B(1/2, α) = B(1/2, α + 1) (α + 1/2) / α.
            return LogBetaHalf(shape + 1.0) + Math.Log(shape + 0.5) - Math.Log(shape);
        }

        var mu = 0.5 / shape;
        return (0.5 * (Math.Log(Math.PI) - Math.Log(shape)))
            + (GammaFunctions.StirlingError(shape) - GammaFunctions.StirlingError(shape + 0.5))
            + (shape * GammaFunctions.Deviance(mu, 1.0 + mu));
    }

    /// <summary>Gets <c>ln(sech(x))</c>, with full accuracy near zero and far out.</summary>
    private static double LogSech(double x)
    {
        x = Math.Abs(x);
        if (x < 1.0)
        {
            // cosh²(x) = 1 + sinh²(x).
            var sinh = Math.Sinh(x);
            return -0.5 * GammaFunctions.LogOnePlus(sinh * sinh);
        }

        return Math.Log(2.0) - x - GammaFunctions.LogOnePlus(Math.Exp(-2.0 * x));
    }

    /// <summary>
    /// Draws the logarithm of a gamma variable, less a term that depends on the shape alone and so cancels from the
    /// difference of two draws. For a large shape that term would round away the digits of the difference.
    /// </summary>
    /// <remarks>
    /// Marsaglia and Tsang (2000), https://doi.org/10.1145/358407.358414. Each try takes a normal value and then a
    /// uniform one. A shape below one takes a further uniform value after the accepted try.
    /// </remarks>
    private static double SampleLogGamma(IRandomSource rng, double shape)
    {
        var d = (shape < 1.0 ? shape + 1.0 : shape) - (1.0 / 3.0);
        var c = 1.0 / (3.0 * Math.Sqrt(d));
        while (true)
        {
            var x = NormalDistribution.Standard.Sample(rng);
            var logUniform = LogUniform(rng);
            var step = c * x;
            var root = 1.0 + step;
            if (root <= 0.0)
            {
                continue;
            }

            // The variable is d times the cube of the root. This is the cube less one.
            var excess = step * (3.0 + (step * (3.0 + step)));
            if (logUniform < (0.5 * x * x) - (d * GammaFunctions.Deviance(excess, root * root * root)))
            {
                var result = 3.0 * GammaFunctions.LogOnePlus(step);
                return shape < 1.0 ? result + (LogUniform(rng) / shape) : result;
            }
        }
    }

    // One less a draw from [0, 1) is never zero.
    private static double LogUniform(IRandomSource rng) => Math.Log(1.0 - rng.NextDouble());

    private void CheckOrder(in ReadOnlyTensorSpan<double> matrix, string name)
    {
        if (matrix.Rank != 2 || matrix.Lengths[0] != Order || matrix.Lengths[1] != Order)
        {
            throw new NumericsArgumentException($"Expected a square matrix of order {Order}.", name);
        }
    }
}
