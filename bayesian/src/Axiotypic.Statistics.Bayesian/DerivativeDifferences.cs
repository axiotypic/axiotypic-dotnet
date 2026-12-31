// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Compares the derivatives of one function with finite differences, one position at a time.</summary>
/// <remarks>
/// The estimates follow C. J. F. Ridders (1982), Accurate computation of F'(x) and F'(x)F''(x),
/// https://doi.org/10.1016/S0141-1195(82)80057-0. Central differences at several steps are extrapolated to a step of zero.
/// The changes between the extrapolations also say how accurate the estimate is.
/// </remarks>
internal sealed class DerivativeDifferences
{
    // The part of a derivative that can differ. A wrong formula nearly always differs by more. The inaccuracy of a solver
    // that stops at a tolerance differs by less.
    private const double Tolerance = 1e-4;

    // The part of the changes in a result that is too small to matter. A solver can leave an error of this size that the
    // finite differences do not show.
    private const double Negligible = 1e-9;

    // The part of a result that rounding can change.
    private const double Rounding = 1.0 / (1L << 52);

    // How many times its error estimate a finite difference can be wrong.
    private const double Safety = 10;

    // The first step, as a part of the size of the input or of its spread in the prior, and the number of halved steps.
    private const double FirstStep = 0.1;
    private const int Steps = 7;

    // How often to halve the first step to stay inside the range where the function has a value.
    private const int MaximumHalvings = 40;

    private readonly CustomFunctionNode _function;
    private readonly DerivativeComparison?[] _comparisons;
    private readonly double[] _ratios;
    private readonly bool[] _failed;
    private readonly int[] _compared;
    private readonly int _count;
    private readonly int _length;

    private readonly double[] _values;
    private readonly double[] _result;
    private readonly double[] _above;
    private readonly double[] _below;
    private readonly double[] _work;
    private readonly double[] _space;
    private readonly double[] _scratch;
    private readonly double[] _upstream;
    private readonly double[] _target;
    private readonly double[] _supplied;
    private readonly double[] _slopes;
    private readonly double[] _rounding;

    /// <param name="node">The function in the graph of the model.</param>
    /// <param name="active">The nodes that depend on a parameter. The model uses no other derivative.</param>
    internal DerivativeDifferences(Expr node, HashSet<Expr> active)
    {
        _function = node.Function!;
        _count = node.Left!.Length;
        _length = node.Length;
        var inputs = _function.Inputs.Length;
        _comparisons = [.. _function.Inputs.Select((input, i) =>
            active.Contains(input) ? new DerivativeComparison(_function.Name, i) : null)];
        _ratios = new double[inputs];
        Array.Fill(_ratios, -1);
        _failed = new bool[inputs];
        _compared = new int[checked(_length * _count)];
        _values = new double[_count];
        _result = new double[_length];
        _above = new double[_length];
        _below = new double[_length];
        _work = new double[_function.WorkspaceLength];
        _space = new double[_function.WorkspaceLength];
        _scratch = new double[_function.WorkspaceLength];
        _upstream = new double[_length];
        _target = new double[_count];
        _supplied = new double[_compared.Length];
        _slopes = new double[checked(Steps * _length)];
        _rounding = new double[_slopes.Length];
    }

    /// <summary>Compares the derivatives at the given positions, each with the joined values of the inputs.</summary>
    internal IEnumerable<DerivativeComparison> Run(double[][] positions, CancellationToken token)
    {
        var spreads = Spreads(positions);
        var results = new double[positions.Length][];
        for (var p = 0; p < positions.Length; p++)
        {
            token.ThrowIfCancellationRequested();
            results[p] = new double[_length];
            _function.Forward(positions[p], _work, results[p]);
        }

        // A constant that the function adds to a result does not change this spread.
        var resultSpreads = Spreads(results);
        for (var p = 0; p < positions.Length; p++)
        {
            token.ThrowIfCancellationRequested();
            positions[p].CopyTo(_values);
            _function.Forward(_values, _work, _result);
            if (!Numerics.VectorKernels.AllFinite(_result))
            {
                continue;
            }

            ReadSupplied(p);
            AddUp(p);
            for (var i = 0; i < _comparisons.Length; i++)
            {
                if (_comparisons[i] is not { } comparison)
                {
                    continue;
                }

                for (var j = _function.Starts[i]; j < _function.Starts[i + 1]; j++)
                {
                    token.ThrowIfCancellationRequested();
                    var size = Size(_values[j], spreads[j]);
                    if (FindSlopes(j, size))
                    {
                        Compare(comparison, i, j, size, resultSpreads);
                    }
                }
            }
        }

        for (var i = 0; i < _comparisons.Length; i++)
        {
            if (_comparisons[i] is { } comparison)
            {
                comparison.Positions = Fewest(_function.Starts[i], _function.Starts[i + 1]);
                comparison.Differs = _failed[i];
                comparison.Passed = comparison.Positions > 0 && !_failed[i] && comparison.TermsAddUp;
                yield return comparison;
            }
        }
    }

    private int Fewest(int start, int end)
    {
        var fewest = int.MaxValue;
        for (var k = 0; k < _length; k++)
        {
            fewest = Math.Min(fewest, TensorPrimitives.Min<int>(_compared.AsSpan((k * _count) + start, end - start)));
        }

        return fewest;
    }

    // Reads the derivatives of one value of the result at a time. The derivative for the result is never one, because a
    // function that forgets to multiply by it would then look right.
    private void ReadSupplied(int position)
    {
        _work.CopyTo(_space, 0);
        for (var k = 0; k < _length; k++)
        {
            var weight = Weight(position, k);
            _upstream.AsSpan().Clear();
            _upstream[k] = weight;
            CallDerivatives();
            for (var j = 0; j < _count; j++)
            {
                _supplied[(k * _count) + j] = _target[j] / weight;
            }
        }
    }

    private static double Weight(int position, int k) => ((position + k) & 1) == 0 ? 2 : -0.5;

    private void CallDerivatives()
    {
        _scratch.AsSpan().Clear();
        _target.AsSpan().Clear();
        _space.CopyTo(_work, 0);
        _function.Reverse(_values, _work, _result, _upstream, _scratch, _target);
    }

    // A density usually depends on several results. A function can be right for each of them alone and still lose a term when
    // it adds them, so call it once with a derivative for every result.
    private void AddUp(int position)
    {
        if (_length == 1)
        {
            return;
        }

        for (var k = 0; k < _length; k++)
        {
            _upstream[k] = Weight(position, k);
        }

        CallDerivatives();
        for (var i = 0; i < _comparisons.Length; i++)
        {
            if (_comparisons[i] is not { } comparison)
            {
                continue;
            }

            for (var j = _function.Starts[i]; j < _function.Starts[i + 1]; j++)
            {
                var (sum, size) = (0.0, 0.0);
                for (var k = 0; k < _length; k++)
                {
                    var term = _upstream[k] * _supplied[(k * _count) + j];
                    sum += term;
                    size += Math.Abs(term);
                }

                // The comparison of each result alone finds a derivative that is not finite.
                if (double.IsFinite(sum) && !(Math.Abs(_target[j] - sum) <= Tolerance * size))
                {
                    comparison.TermsAddUp = false;
                }
            }
        }
    }

    // A step must stay small beside the value, which can be close to the edge of its range, and beside the spread, because
    // a value such as a year is far larger than its changes.
    private static double Size(double value, double spread)
    {
        var size = Math.Abs(value);
        return size > 0 && spread > 0 ? Math.Min(size, spread) : Math.Max(size, spread) is > 0 and var known ? known : 1;
    }

    private static double[] Spreads(double[][] positions)
    {
        var spreads = new double[positions[0].Length];
        for (var j = 0; j < spreads.Length; j++)
        {
            // The check never compares a position where an input or a result is not finite.
            var values = positions.Select(position => position[j]).Where(double.IsFinite).DefaultIfEmpty().ToArray();
            var mean = values.Average();
            spreads[j] = Math.Sqrt(values.Average(value => (value - mean) * (value - mean)));
        }

        return spreads;
    }

    // Writes the central differences of every result for each step. Returns false if the function has no finite value there.
    private bool FindSlopes(int j, double size)
    {
        var step = FirstStep * size;
        for (var halvings = 0; halvings < MaximumHalvings && !TryDifference(j, step, 0); halvings++)
        {
            step /= 2;
        }

        for (var level = 0; level < Steps; level++, step /= 2)
        {
            if (!TryDifference(j, step, level))
            {
                return false;
            }
        }

        return true;
    }

    private bool TryDifference(int j, double step, int level)
    {
        var center = _values[j];
        var (high, low) = (center + step, center - step);
        _values[j] = high;
        _function.Forward(_values, _work, _above);
        _values[j] = low;
        _function.Forward(_values, _work, _below);
        _values[j] = center;
        for (var k = 0; k < _length; k++)
        {
            // Divide by the step after rounding.
            var slope = (_above[k] - _below[k]) / (high - low);
            if (!double.IsFinite(slope))
            {
                return false;
            }

            _slopes[(level * _length) + k] = slope;
            _rounding[(level * _length) + k] = Rounding * (Math.Abs(_above[k]) + Math.Abs(_below[k])) / (high - low);
        }

        return true;
    }

    private void Compare(DerivativeComparison comparison, int input, int j, double size, double[] resultSpreads)
    {
        for (var k = 0; k < _length; k++)
        {
            var (estimate, error) = Extrapolate(k);
            var supplied = _supplied[(k * _count) + j];
            var difference = Math.Abs(supplied - estimate);
            var uncertainty = Safety * error;

            // The derivative of a result that changes by its own size or spread while the input changes by its size.
            var typical = Math.Min(Math.Abs(_result[k]), resultSpreads[k]) / size;
            var accepted = (Tolerance * Math.Max(Math.Abs(supplied), Math.Abs(estimate))) + (Negligible * typical);

            // A derivative that is not finite makes the difference NaN or infinite. Both count as a failure.
            var failed = !(difference <= accepted + uncertainty) || !double.IsFinite(supplied);

            // Agreement shows nothing if the estimate could as well have the other sign. A derivative of zero has no sign.
            // It is right if the result does not change at all, or if any change is too small to matter.
            var decided = failed || (Math.Abs(supplied) <= Negligible * typical
                ? uncertainty <= Tolerance * typical || (supplied == 0 && IsUnchanged(k))
                : difference <= accepted && uncertainty < Math.Abs(estimate));
            if (decided)
            {
                _compared[(k * _count) + j]++;
            }

            // Report a comparison that decides nothing only if there is no other.
            var ratio = difference == 0 ? 0 : difference / (accepted + uncertainty);
            ratio = double.IsNaN(ratio) || !double.IsFinite(supplied) ? double.PositiveInfinity : ratio;
            ratio += decided ? 1 : 0;
            if (ratio > _ratios[input])
            {
                _ratios[input] = ratio;
                comparison.InputElement = j - _function.Starts[input];
                comparison.ResultElement = k;
                comparison.InputValue = _values[j];
                comparison.Supplied = supplied;
                comparison.Estimated = estimate;
            }

            _failed[input] |= failed;
        }
    }

    private bool IsUnchanged(int k)
    {
        for (var level = 0; level < Steps; level++)
        {
            if (_slopes[(level * _length) + k] != 0)
            {
                return false;
            }
        }

        return true;
    }

    // Each pass removes the next even power of the step from the error of the differences. A smaller step also makes rounding
    // matter more, so the best estimate is the one with the smallest sum of both errors.
    private (double Estimate, double Error) Extrapolate(int k)
    {
        Span<double> row = stackalloc double[Steps];
        var best = _slopes[k];
        var error = double.PositiveInfinity;
        row[0] = best;
        for (var level = 1; level < Steps; level++)
        {
            var previous = row[0];
            row[0] = _slopes[(level * _length) + k];
            var factor = 4.0;
            for (var order = 1; order <= level; order++, factor *= 4)
            {
                var next = row[order - 1] + ((row[order - 1] - previous) / (factor - 1));
                var change = Math.Max(Math.Abs(next - row[order - 1]), Math.Abs(next - previous)) +
                    _rounding[(level * _length) + k];
                if (change <= error)
                {
                    (best, error) = (next, change);
                }

                previous = row[order];
                row[order] = next;
            }
        }

        return (best, error);
    }
}
