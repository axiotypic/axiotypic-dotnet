// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>One pass over the design and the simultaneous check of the resulting column totals.</summary>
internal sealed class MatrixCycle
{
    private static readonly double s_productThreshold = Math.ScaleB(double.Epsilon, 106);

    private readonly SufficientStatistics _problem;
    private readonly double[] _transpose;
    private readonly double[] _targets;
    private readonly double[] _scales;
    private readonly bool[] _indicators;
    private readonly double[] _logs;

    internal MatrixCycle(SufficientStatistics problem)
    {
        _problem = problem;
        var (rows, columns) = (problem.Design.RowCount, problem.Design.ColumnCount);
        _transpose = new double[checked(rows * columns)];
        _targets = new double[columns];
        _scales = new double[columns];
        _indicators = new bool[columns];
        _logs = new double[rows];
        Means = new double[rows];
        if (!problem.InitialCounts.IsEmpty)
            PinnedPrimitives.Log(problem.InitialCounts, _logs);
        else if (problem.Offset is { } offset)
            offset.Values.CopyTo(_logs);
    }

    internal ReadOnlyTensorSpan<double> Transpose => new(_transpose, [_targets.Length, _logs.Length]);

    internal MatrixFitError? PrepareStart(int rank, CancellationToken cancellationToken) =>
        MatrixConstraints.Prepare(_problem, _scales, rank, _logs, cancellationToken);

    internal double[] Means { get; }

    private Span<double> Column(int column) => _transpose.AsSpan(column * _logs.Length, _logs.Length);

    // Scale each equation separately so that changing the units of a score changes neither the rank nor the stopping test.
    internal MatrixFitError? Prepare(int column)
    {
        var values = Column(column);
        var indicator = true;
        double low = 0, high = 0;
        for (var row = 0; row < values.Length; row++)
        {
            var x = values[row] = _problem.Design[row, column];
            indicator &= x is 0 or 1;
            low = Math.Min(low, x);
            high = Math.Max(high, x);
        }

        var target = _problem.Targets[column];
        var scale = Math.Max(-low, high);
        _scales[column] = scale == 0 ? 1 : scale;
        _indicators[column] = indicator;
        if (scale == 0)
            return target == 0 ? null : MatrixFitError.IncompatibleTargets;
        if ((low == 0 && target < 0) || (high == 0 && target > 0))
            return MatrixFitError.IncompatibleTargets;
        if ((low == 0 || high == 0) && target == 0)
            return MatrixFitError.BoundaryTarget;

        _targets[column] = target / scale;
        if (!double.IsFinite(_targets[column]) || (target != 0 && _targets[column] == 0))
            return MatrixFitError.NumericalFailure;
        for (var i = 0; i < values.Length; i++)
        {
            var scaled = values[i] / scale;
            if (values[i] != 0 && scaled == 0)
                return MatrixFitError.NumericalFailure;
            values[i] = scaled;
        }

        return null;
    }

    /// <summary>Updates each column once. Returns the column if a step cannot be taken.</summary>
    internal int? Sweep(CancellationToken cancellationToken)
    {
        for (var column = 0; column < _targets.Length; column++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = Column(column);
            if (_indicators[column])
            {
                if (_targets[column] != 0)
                    AdjustIndicator(values, _targets[column]);
            }
            else if (!CoordinateSolve.Adjust(values, _targets[column], _logs, cancellationToken))
                return column;
        }

        return null;
    }

    // Multiply selected means by target / sum. Remove the common log scale first, even when exp(peak) would overflow.
    private void AdjustIndicator(ReadOnlySpan<double> values, double target)
    {
        var peak = double.NegativeInfinity;
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] != 0)
                peak = Math.Max(peak, _logs[i]);
        }

        // Match the precision of Check. Repeating a rounded sum can stall even a fit that starts at the solution.
        DoubleDouble sum = 0;
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] != 0)
                sum += Math.Exp(_logs[i] - peak);
        }

        var shift = Math.Log(target) - Math.Log(sum.High);
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] != 0)
                _logs[i] = (_logs[i] - peak) + shift;
        }
    }

    internal MarginCheck Check(CancellationToken cancellationToken)
    {
        PinnedPrimitives.Exp(_logs, Means);
        var smallest = TensorPrimitives.Min<double>(Means);
        // A later sweep can bring a finite log mean back into range. Avoid multiplying infinity by zero in
        // unrelated columns, and distinguish a row that no column can ever change.
        for (var row = 0; row < Means.Length; row++)
        {
            if (double.IsFinite(Means[row]))
                continue;
            for (var column = 0; column < _targets.Length; column++)
            {
                if (Column(column)[row] != 0 && double.IsFinite(_logs[row]))
                    return new MarginCheck(double.PositiveInfinity, double.PositiveInfinity, column, 0, smallest);
            }

            return new MarginCheck(double.NaN, double.NaN, 0, 0, smallest);
        }

        double absolute = 0, scaled = 0;
        var worst = 0;
        for (var column = 0; column < _targets.Length; column++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var error = AbsoluteError(column);
            var share = error / Math.Max(1, Math.Abs(_targets[column]));
            if (share > scaled)
                worst = column;
            absolute = Math.Max(absolute, error);
            scaled = Math.Max(scaled, share);
        }

        return new MarginCheck(absolute, scaled, worst, 0, smallest);
    }

    // Rounding a score before multiplying by a count can hide a forced zero. Form the residual in the
    // original equation, using an exact power of two to keep products in range, then change its units.
    private double AbsoluteError(int column)
    {
        var scale = _scales[column];
        if (double.IsPow2(scale))
        {
            var values = Column(column);
            DoubleDouble residual = -_targets[column];
            for (var row = 0; row < Means.Length; row++)
                residual += Product(values[row], Means[row]);
            return Math.Abs(residual.High);
        }

        var exponent = -Math.ILogB(scale) - 1;
        DoubleDouble difference = -Math.ScaleB(_problem.Targets[column], exponent);
        for (var row = 0; row < Means.Length; row++)
            difference += Product(Math.ScaleB(_problem.Design[row, column], exponent), Means[row]);
        return Math.Abs(difference.High) / Math.ScaleB(scale, exponent);
    }

    // The rounding error of a product can be smaller than double.Epsilon even when the product is nonzero.
    private static DoubleDouble Product(double score, double mean)
    {
        var product = (DoubleDouble)score * mean;
        if (Math.Abs(product.High) < s_productThreshold && score != 0 && mean != 0)
        {
            if (product.High == 0)
                return double.NaN;

            // A product has at most 106 significant bits. Lift both parts by that many places and
            // check that the low part kept the whole remainder. A lost bit can hide a forced zero.
            var remainder = Math.FusedMultiplyAdd(score, Math.ScaleB(mean, 106), -Math.ScaleB(product.High, 106));
            if (remainder != Math.ScaleB(product.Low, 106))
                return double.NaN;
        }
        return product;
    }
}
