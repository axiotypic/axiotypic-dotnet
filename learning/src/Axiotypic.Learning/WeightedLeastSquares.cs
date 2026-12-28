// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Learning;

/// <summary>Minimizes Σw(y − b − xᵀβ)², with an optional penalty, by a QR factorization of rows times √w.</summary>
/// <remarks>
/// The column of the intercept is then √w and not constant, so the solver in Numerics cannot subtract an origin from a
/// column. This does so first, and puts the origins back into the fitted predictor.
/// </remarks>
internal sealed class WeightedLeastSquares
{
    private readonly double[] _roots;

    // Null if the intercept has a penalty. A shift would then change the problem.
    private readonly double[]? _origins;

    /// <param name="features">The features.</param>
    /// <param name="representatives">The columns to use, or null for all of them.</param>
    /// <param name="weights">One weight above 0 for each row.</param>
    /// <param name="penalizedConstant">The value of the intercept's column, or null if the intercept has no
    /// penalty.</param>
    /// <param name="penaltyRoots">Square roots of the penalties, starting with that of the intercept, or none.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    internal WeightedLeastSquares(in ReadOnlyTensorSpan<double> features, int[]? representatives,
        ReadOnlySpan<double> weights, double? penalizedConstant, double[] penaltyRoots, CancellationToken cancellationToken)
    {
        var rows = weights.Length;
        var columns = (representatives?.Length ?? (int)features.Lengths[1]) + 1;
        _roots = new double[rows];
        PinnedPrimitives.Sqrt(weights, _roots);

        // Bring the largest root just below 1, so that no product overflows. The penalties take the same factor. Limit
        // the upward shift so that their roots stay below 2^1022.
        var shift = -1 - Math.ILogB(TensorPrimitives.Max<double>(_roots));
        var largest = penaltyRoots.Length > 0 ? TensorPrimitives.Max<double>(penaltyRoots) : 0;
        if (largest > 0)
        {
            shift = Math.Min(shift, 1021 - Math.ILogB(largest));
        }

        PinnedPrimitives.ScaleB(_roots, shift, _roots);
        PinnedPrimitives.ScaleB(penaltyRoots, shift, penaltyRoots);

        _origins = penalizedConstant is null ? new double[columns] : null;
        var design = new double[checked(rows * columns)];
        var constant = penalizedConstant ?? 1;
        for (var i = 0; i < rows; i++)
        {
            design[i * columns] = _roots[i] * constant;
        }

        var scratch = ArrayPool<double>.Shared.Rent(rows);
        try
        {
            for (var j = 1; j < columns; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var column = DenseData.ReadColumn(features, representatives?[j - 1] ?? j - 1, scratch.AsSpan(0, rows));
                var origin = 0.0;
                if (_origins is not null)
                {
                    _origins[j] = origin = new SampleCenter<double, double>(column).Origin;
                }

                for (var i = 0; i < rows; i++)
                {
                    design[i * columns + j] = (column[i] - origin) * _roots[i];
                }
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(scratch);
        }

        Solver = LeastSquares.CreateRidge(new ReadOnlyTensorSpan<double>(design, [rows, columns]), includeIntercept: false,
            penaltyRoots);
    }

    internal LeastSquares Solver { get; }

    /// <summary>Fits the targets. With a penalty on the intercept, the first slope is that of its column.</summary>
    internal MultipleLinearRegressionPredictor FitPredictor(ReadOnlySpan<double> targets)
    {
        var center = _origins is null ? 0 : new SampleCenter<double, double>(targets).Origin;
        var response = new double[targets.Length];
        for (var i = 0; i < response.Length; i++)
        {
            response[i] = (targets[i] - center) * _roots[i];
        }

        var predictor = Solver.FitPredictor<double>(response);
        if (_origins is null)
        {
            return predictor;
        }

        // The solver wrote y − c as Σ v 2^(r − e) (x − o), with an exponent e for each column and r for the response. A
        // predictor with an intercept subtracts o 2^−e from x 2^−e, and its intercept has no exponent of its own.
        var estimates = predictor.Estimates;
        var exponents = (int[])predictor.Exponents.Clone();
        var origins = new double[_origins.Length];
        for (var j = 1; j < origins.Length; j++)
        {
            origins[j] = Math.ScaleB(_origins[j], -exponents[j]);
        }

        var shift = -exponents[0];
        exponents[0] = 0;
        var (weights, small) = (estimates.Weights, estimates.SmallWeights);
        weights[0] = Math.ScaleB(weights[0], shift);
        if (small is not null)
        {
            small[0] = Math.ScaleB(small[0], shift);
        }

        var responseOrigin = Math.ScaleB(center, -estimates.ResponseExponent);
        var coefficients = LeastSquares.RestoreCoefficients(weights, small, responseOrigin, estimates.ResponseExponent,
            hasIntercept: true, origins, exponents);
        return new MultipleLinearRegressionPredictor(new LeastSquares.Estimates(coefficients, weights, small, responseOrigin,
            estimates.ResponseExponent), intercept: true, origins, exponents);
    }
}
