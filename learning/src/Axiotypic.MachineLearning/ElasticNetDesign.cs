// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// The data that ElasticNetSolver works with. CenteredScale turns each column of features into a vector zⱼ and the targets
// into a vector t, all with mean 0 and norm 1. A design keeps enough of the residual r = t − Σ zⱼvⱼ to give any zⱼᵀr. It
// starts with slopes of zero, so r = t.
internal abstract class ElasticNetDesign
{
    private protected ElasticNetDesign(int columns) => Scales = new CenteredScale[columns];

    internal CenteredScale[] Scales { get; }

    internal CenteredScale TargetScale { get; private protected set; }

    // zⱼᵀr.
    internal abstract double Gradient(int column);

    // Updates r after a step in vⱼ.
    internal abstract void Move(int column, double step);

    // Computes Σ zⱼdⱼ over the given columns, where direction[k] belongs to columns[k]. Returns its squared norm.
    internal abstract double SetDirection(ReadOnlySpan<int> columns, ReadOnlySpan<double> direction);

    // Updates r after a step along that direction.
    internal abstract void MoveAlongDirection(ReadOnlySpan<int> columns, ReadOnlySpan<double> direction, double step);

    // Returns the distance ‖t − Σ zⱼvⱼ − r‖ for these slopes. The rounding of each step adds to it. The features and targets
    // are the ones that the design came from.
    internal abstract double Check(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> slopes, CancellationToken cancellationToken);

    // ‖r‖² for the slopes that r belongs to.
    internal abstract double ResidualSquares(ReadOnlySpan<double> slopes);

    internal static ElasticNetDesign Create(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        CancellationToken cancellationToken)
    {
        // The products of n rows and p columns take p² numbers, and a copy takes np. The products also make each step
        // cheaper if p < n. But they cost np² operations, so use them for few columns only.
        const int MostProducts = 500;
        var (rows, columns) = ((int)features.Lengths[0], (int)features.Lengths[1]);
        return columns <= Math.Min(rows, MostProducts)
            ? new ProductDesign(features, targets, cancellationToken)
            : new ColumnDesign(features, targets, cancellationToken);
    }

    private protected static void ReadColumn(in ReadOnlyTensorSpan<double> features, int column, Span<double> destination)
    {
        var values = DenseData.ReadColumn(features, column, destination);
        if (values != destination)
        {
            values.CopyTo(destination);
        }
    }

    // Keeps every zⱼ and the residual.
    private sealed class ColumnDesign : ElasticNetDesign
    {
        private readonly int _rows;
        private readonly double[] _columns;
        private readonly double[] _targets;
        private readonly double[] _residual;
        private readonly double[] _image;

        internal ColumnDesign(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            CancellationToken cancellationToken) : base((int)features.Lengths[1])
        {
            if (features.FlattenedLength > Array.MaxLength)
            {
                throw new ArgumentException("The features exceed the maximum array length.", nameof(features));
            }

            _rows = targets.Length;
            _targets = targets.ToArray();
            TargetScale = CenteredScale.LearnAndApply(_targets);
            _residual = [.. _targets];
            _image = new double[_rows];
            _columns = new double[_rows * Scales.Length];
            for (var j = 0; j < Scales.Length; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadColumn(features, j, Column(j));
                Scales[j] = CenteredScale.LearnAndApply(Column(j));
            }
        }

        private Span<double> Column(int column) => _columns.AsSpan(column * _rows, _rows);

        internal override double Gradient(int column) => PinnedPrimitives.Dot<double>(Column(column), _residual);

        internal override void Move(int column, double step) =>
            PinnedPrimitives.MultiplyAdd(Column(column), -step, _residual, _residual);

        internal override double SetDirection(ReadOnlySpan<int> columns, ReadOnlySpan<double> direction)
        {
            Array.Clear(_image);
            for (var k = 0; k < columns.Length; k++)
            {
                PinnedPrimitives.MultiplyAdd(Column(columns[k]), direction[k], _image, _image);
            }

            return PinnedPrimitives.SumOfSquares<double>(_image);
        }

        internal override void MoveAlongDirection(ReadOnlySpan<int> columns, ReadOnlySpan<double> direction, double step) =>
            PinnedPrimitives.MultiplyAdd(_image, -step, _residual, _residual);

        internal override double Check(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            ReadOnlySpan<double> slopes, CancellationToken cancellationToken)
        {
            _targets.CopyTo(_image, 0);
            for (var j = 0; j < slopes.Length; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (slopes[j] != 0)
                {
                    PinnedPrimitives.MultiplyAdd(Column(j), -slopes[j], _image, _image);
                }
            }

            PinnedPrimitives.Subtract<double>(_image, _residual, _image);
            return Math.Sqrt(PinnedPrimitives.SumOfSquares<double>(_image));
        }

        internal override double ResidualSquares(ReadOnlySpan<double> slopes) =>
            PinnedPrimitives.SumOfSquares<double>(_residual);
    }

    // Keeps the products ZᵀZ and Zᵀt, and the gradient Zᵀr that follows from them. With large slopes that offset each other,
    // the rounding error of the products matters. So a check makes the steps since the last check in r itself, and computes
    // Zᵀr from that. The steps that follow are small and add little error.
    private sealed class ProductDesign : ElasticNetDesign
    {
        private readonly double[] _residual;
        private readonly double[] _steps;
        private readonly double[] _buffer;
        private readonly int _block;
        private readonly double[] _products;
        private readonly double[] _targetProducts;
        private readonly double[] _gradient;
        private readonly double[] _image;

        internal ProductDesign(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            CancellationToken cancellationToken) : base((int)features.Lengths[1])
        {
            var width = Scales.Length;
            _residual = targets.ToArray();
            TargetScale = CenteredScale.LearnAndApply(_residual);
            for (var j = 0; j < width; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadColumn(features, j, _residual);
                Scales[j] = CenteredScale.LearnAndApply(_residual);
            }

            targets.CopyTo(_residual);
            TargetScale.Apply(_residual);
            _steps = new double[width];
            _products = new double[width * width];
            _targetProducts = new double[width];
            _image = new double[width];
            const int BlockValues = 32_768;
            _block = Math.Clamp(BlockValues / (width + 1), 1, targets.Length);
            _buffer = new double[(width + 1) * _block];
            for (var start = 0; start < targets.Length; start += _block)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddProducts(ReadBlock(features, start));
            }

            _gradient = [.. _targetProducts];

            // Mirror the lower triangle, so that each column has its products side by side.
            for (var j = 0; j < width; j++)
            {
                for (var k = 0; k < j; k++)
                {
                    _products[k * width + j] = _products[j * width + k];
                }
            }
        }

        // Copies the zⱼ for a block of rows to the buffer, one after the other. Returns the residual for those rows.
        private Span<double> ReadBlock(in ReadOnlyTensorSpan<double> features, int start)
        {
            var length = Math.Min(_block, _residual.Length - start);
            var rows = features[start..(start + length), ..];
            for (var j = 0; j < Scales.Length; j++)
            {
                var column = _buffer.AsSpan(j * length, length);
                if (Scales[j].Norm == 0)
                {
                    column.Clear();
                    continue;
                }

                ReadColumn(rows, j, column);
                Scales[j].Apply(column);
            }

            return _residual.AsSpan(start, length);
        }

        private void AddProducts(ReadOnlySpan<double> targets)
        {
            // Matrix.SymmetricRankK also mirrors its result. For blocks this small, that takes more than twice as long.
            var (width, length) = (Scales.Length, targets.Length);
            for (var j = 0; j < width; j++)
            {
                var column = _buffer.AsSpan(j * length, length);
                _targetProducts[j] += PinnedPrimitives.Dot(column, targets);
                for (var k = 0; k <= j; k++)
                {
                    _products[j * width + k] += PinnedPrimitives.Dot<double>(column, _buffer.AsSpan(k * length, length));
                }
            }
        }

        internal override double Gradient(int column) => _gradient[column];

        private ReadOnlySpan<double> Products(int column) =>
            _products.AsSpan(column * _gradient.Length, _gradient.Length);

        internal override void Move(int column, double step)
        {
            _steps[column] += step;
            PinnedPrimitives.MultiplyAdd(Products(column), -step, _gradient, _gradient);
        }

        internal override double SetDirection(ReadOnlySpan<int> columns, ReadOnlySpan<double> direction)
        {
            Array.Clear(_image);
            for (var k = 0; k < columns.Length; k++)
            {
                PinnedPrimitives.MultiplyAdd(Products(columns[k]), direction[k], _image, _image);
            }

            var squares = 0.0;
            for (var k = 0; k < columns.Length; k++)
            {
                squares += direction[k] * _image[columns[k]];
            }

            return squares;
        }

        internal override void MoveAlongDirection(ReadOnlySpan<int> columns, ReadOnlySpan<double> direction, double step)
        {
            for (var k = 0; k < columns.Length; k++)
            {
                _steps[columns[k]] += step * direction[k];
            }

            PinnedPrimitives.MultiplyAdd(_image, -step, _gradient, _gradient);
        }

        internal override double Check(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            ReadOnlySpan<double> slopes, CancellationToken cancellationToken)
        {
            Array.Clear(_gradient);
            var squares = 0.0;
            for (var start = 0; start < _residual.Length; start += _block)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var residual = ReadBlock(features, start);
                var length = residual.Length;
                var exact = _buffer.AsSpan(slopes.Length * length, length);
                targets.Slice(start, length).CopyTo(exact);
                TargetScale.Apply(exact);
                for (var j = 0; j < slopes.Length; j++)
                {
                    var column = _buffer.AsSpan(j * length, length);
                    if (slopes[j] != 0)
                    {
                        PinnedPrimitives.MultiplyAdd(column, -slopes[j], exact, exact);
                    }

                    if (_steps[j] != 0)
                    {
                        PinnedPrimitives.MultiplyAdd(column, -_steps[j], residual, residual);
                    }
                }

                PinnedPrimitives.Subtract(exact, residual, exact);
                squares += PinnedPrimitives.SumOfSquares<double>(exact);
                for (var j = 0; j < slopes.Length; j++)
                {
                    _gradient[j] += PinnedPrimitives.Dot<double>(_buffer.AsSpan(j * length, length), residual);
                }
            }

            Array.Clear(_steps);
            return Math.Sqrt(squares);
        }

        // ‖t − Zv‖² = ‖t‖² − v·Zᵀt − v·Zᵀr, and ‖t‖ is 1. Rounding can take this below zero if the fit is almost exact.
        internal override double ResidualSquares(ReadOnlySpan<double> slopes) => Math.Max(0,
            1 - PinnedPrimitives.Dot(slopes, _targetProducts) - PinnedPrimitives.Dot(slopes, _gradient));
    }
}
