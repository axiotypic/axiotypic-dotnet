// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The distribution of Lewandowski, Kurowicka and Joe (2009) for a correlation matrix. Its density is proportional to
/// the determinant raised to the power η − 1. Each instance is immutable, so it can be shared between threads.
/// </summary>
/// <remarks>
/// <para>
/// With η = 1 the density is constant over valid correlation matrices. In more than two dimensions this still
/// leaves more ways to get an individual correlation near zero than near ±1. Increasing η favors weaker
/// correlations.
/// </para>
/// <para>
/// The paper is at https://doi.org/10.1016/j.jmva.2009.04.008. Its vine construction makes the partial correlations
/// independent, and (1 + c) / 2 has a symmetric beta distribution whose shape depends on the column of c.
/// </para>
/// </remarks>
public sealed class LkjCorrelationDistribution
{
    // The largest order whose square fits an Int32.
    private const int LargestOrder = 46_340;

    // For each column, the shape of its partial correlations.
    private readonly double[] _shapes;

    // The part of each log density that is the same for every matrix. It can be so large that adding it more than once
    // would round away the rest, so each density adds it last.
    private readonly double _coordinateConstant;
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
        var constant = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var j = 0; j < order - 1; j++)
        {
            var shape = eta + (0.5 * (order - 2 - j));
            _shapes[j] = shape;
            constant.Add(-(order - 1 - j) * LogBetaHalf(shape));
        }

        _factorConstant = constant.GetSum();
        _coordinateConstant = _factorConstant - (CoordinateCount * Math.Log(2.0));
    }

    /// <summary>Gets the number of rows and columns of the correlation matrix.</summary>
    public int Order { get; }

    /// <summary>Gets the shape η.</summary>
    public double Eta { get; }

    /// <summary>Gets the normalized log density of a lower Cholesky factor.</summary>
    /// <remarks>
    /// A Cholesky factor L stores the correlation matrix as L times its transpose. Entries above the diagonal of L are
    /// zero. Each row has length one because every variable has correlation one with itself.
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

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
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

            // Combine the terms of the power before multiplying to avoid cancellation near η = 1 or 1/2.
            // Double the product last because twice a large η can overflow.
            var halfPower = Eta + (0.5 * (Order - 3 - i));
            sum.Add(2.0 * (halfPower * logDiagonal));
        }

        return sum.GetSum() + _factorConstant;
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

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var k = 0;
        for (var i = 1; i < Order; i++)
        {
            for (var j = 0; j < i; j++)
            {
                sum.Add(2.0 * (_shapes[j] * LogSech(0.5 * t[k++])));
            }
        }

        return sum.GetSum() + _coordinateConstant;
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
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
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
                t[k++] = rng.NextBetaLogit(_shapes[j], _shapes[j]);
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

    private void CheckOrder(in ReadOnlyTensorSpan<double> matrix, string name)
    {
        if (matrix.Rank != 2 || matrix.Lengths[0] != Order || matrix.Lengths[1] != Order)
        {
            throw new NumericsArgumentException($"Expected a square matrix of order {Order}.", name);
        }
    }
}
