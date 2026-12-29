// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The variance that a function of counts keeps when a sampling plan fixes totals.</summary>
/// <remarks>
/// Let h be the change in the function for one more observation in a cell with the count n, and N the fixed total to which the
/// cell belongs. The variance is Σ n (h − m)², where m = Σ n h / N is the mean of h over the observations. So the entries
/// √n (h − m) are the square root of the variance. One more entry for each total stands for the cells outside the list, whose
/// h is zero.
/// </remarks>
internal sealed class FixedTotals
{
    // The slopes of one total are equal apart from rounding if their spread is at most this share of the largest.
    private const double Rounding = 1e-14;

    private readonly DoubleDouble[] _counts;
    private readonly int[] _groups;
    private readonly DoubleDouble[] _totals;
    private readonly double[] _outside;
    private readonly DoubleDouble[] _means;
    private readonly double[] _lowest;
    private readonly double[] _highest;

    /// <param name="counts">The positive count of each cell. This instance keeps the array.</param>
    /// <param name="groups">The position of the fixed total of each cell, or -1 if it has none. This instance keeps the array.
    /// </param>
    /// <param name="totals">The fixed totals, or none to take the sums of the counts. This instance keeps the array.</param>
    internal FixedTotals(DoubleDouble[] counts, int[] groups, DoubleDouble[]? totals = null)
    {
        (_counts, _groups) = (counts, groups);
        var sums = new DoubleDouble[totals?.Length ?? groups.Max() + 1];
        for (var i = 0; i < counts.Length; i++)
        {
            if (groups[i] >= 0)
                sums[groups[i]] += counts[i];
        }

        _totals = totals ?? sums;
        _outside = new double[sums.Length];
        for (var k = 0; k < sums.Length; k++)
            _outside[k] = (_totals[k] - sums[k]).High;
        (_means, _lowest, _highest) = (new DoubleDouble[sums.Length], new double[sums.Length], new double[sums.Length]);
    }

    /// <summary>Gets the number of entries for one function.</summary>
    internal int Width => _counts.Length + _totals.Length;

    /// <summary>Writes the square root of the variance of one function.</summary>
    /// <param name="slopes">The change in the function for one more observation in each cell.</param>
    /// <param name="row">Takes the entries. The products of two rows are the covariance of two functions.</param>
    internal void Write(ReadOnlySpan<DoubleDouble> slopes, Span<double> row)
    {
        for (var k = 0; k < _totals.Length; k++)
        {
            _means[k] = 0;
            _lowest[k] = _outside[k] > 0 ? 0 : double.PositiveInfinity;
            _highest[k] = _outside[k] > 0 ? 0 : double.NegativeInfinity;
        }

        for (var i = 0; i < slopes.Length; i++)
        {
            if (_groups[i] is >= 0 and var k)
            {
                _means[k] += _counts[i] * slopes[i];
                _lowest[k] = Math.Min(_lowest[k], slopes[i].High);
                _highest[k] = Math.Max(_highest[k], slopes[i].High);
            }
        }

        for (var k = 0; k < _totals.Length; k++)
        {
            _means[k] /= _totals[k];
            row[slopes.Length + k] = IsConstant(k) ? 0 : -Math.Sqrt(_outside[k]) * _means[k].High;
        }

        for (var i = 0; i < slopes.Length; i++)
        {
            var k = _groups[i];
            row[i] = k < 0 ? Math.Sqrt(_counts[i].High) * slopes[i].High
                : IsConstant(k) ? 0 : Math.Sqrt(_counts[i].High) * (slopes[i] - _means[k]).High;
        }
    }

    private bool IsConstant(int k) =>
        _highest[k] - _lowest[k] <= Rounding * Math.Max(Math.Abs(_lowest[k]), Math.Abs(_highest[k]));
}
