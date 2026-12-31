// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class MultivariateNormal
{
    internal int WorkspaceLength => checked(Columns * Columns + Columns);

    internal static int Pair(int i, int j) => i * (i - 1) / 2 + j;

    // Factor the correlation before applying the standard deviations, which need not have representable squares.
    // For a factor model the loadings already include the correlations of the factors.
    internal bool TryFactor(ReadOnlySpan<double> parameters, ReadOnlySpan<int> columns, Span<double> lower)
    {
        var entries = parameters[Columns..];
        var n = columns.IsEmpty ? Columns : columns.Length;
        for (var i = 0; i < n; i++)
        {
            var a = columns.IsEmpty ? i : columns[i];
            var scale = parameters[a];
            if (!double.IsFinite(scale) || (Factors == 0 ? scale <= 0 : scale < 0))
            {
                return false;
            }

            var row = lower.Slice(i * n, n);
            for (var j = 0; j <= i; j++)
            {
                var b = columns.IsEmpty ? j : columns[j];
                var covariance = Factors == 0
                    ? i == j ? 1 : entries[Pair(a, b)]
                    : PinnedPrimitives.Dot(entries.Slice(a * Factors, Factors), entries.Slice(b * Factors, Factors))
                        + (i == j ? scale : 0);
                var residual = covariance - PinnedPrimitives.Dot(row[..j], lower.Slice(j * n, j));
                if (i == j)
                {
                    // A singular matrix can leave a small positive pivot through rounding in either dot product.
                    var tolerance = Math.Max(n, Factors) * DoubleConstants.MachineEpsilon;
                    if (!(residual > tolerance * covariance) || !double.IsFinite(residual))
                    {
                        return false;
                    }

                    row[j] = Math.Sqrt(residual);
                }
                else
                {
                    row[j] = residual / lower[j * n + j];
                }
            }
        }

        return true;
    }

    internal bool Generate(ReadOnlySpan<double> mean, ReadOnlySpan<double> parameters, Span<double> work,
        Span<double> values, IRandomSource? rng)
    {
        var lower = work[..^Columns];
        if (!TryFactor(parameters, default, lower))
        {
            return false;
        }

        var z = work[^Columns..];
        for (var row = 0; row < values.Length / Columns; row++)
        {
            for (var i = 0; i < Columns; i++)
            {
                var value = mean[MeanIndex(row, i)];
                if (rng is not null)
                {
                    z[i] = NormalDistribution.Standard.Sample(rng);
                    var noise = PinnedPrimitives.Dot(lower.Slice(i * Columns, i + 1), z[..(i + 1)]);
                    value = Math.FusedMultiplyAdd(Factors == 0 ? parameters[i] : 1, noise, value);
                }

                values[row * Columns + i] = value;
            }
        }

        return true;
    }
}

internal sealed class MultivariateNormalNode
{
    private readonly MultivariateNormal _normal;
    private readonly double[] _data;
    private readonly record struct Pattern(int[] Columns, int[] Rows);
    private readonly Pattern[] _patterns;

    internal MultivariateNormalNode(MultivariateNormal normal, double[] data)
    {
        _normal = normal;
        _data = data;
        var groups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var complete = new List<int>();
        var mask = new char[Columns];
        for (var row = 0; row < data.Length / Columns; row++)
        {
            var count = 0;
            for (var i = 0; i < Columns; i++)
            {
                var missing = double.IsNaN(data[row * Columns + i]);
                mask[i] = missing ? '0' : '1';
                count += missing ? 0 : 1;
            }

            if (count == Columns)
            {
                complete.Add(row);
            }
            else if (count > 0)
            {
                var key = new string(mask);
                if (!groups.TryGetValue(key, out var rows))
                {
                    groups.Add(key, rows = []);
                }

                rows.Add(row);
            }
        }

        // Even without a complete row the full covariance must be valid. Factor it last so the reverse
        // pass can reuse it. Refactor the smaller subsets to keep storage independent of the number of patterns.
        var all = Enumerable.Range(0, Columns).ToArray();
        var patterns = new List<Pattern>();
        foreach (var (key, rows) in groups)
        {
            patterns.Add(new Pattern([.. all.Where(i => key[i] == '1')], [.. rows]));
        }

        patterns.Add(new Pattern(all, [.. complete]));
        _patterns = [.. patterns];
        WorkspaceLength = checked(normal.WorkspaceLength + Math.Max(data.Length, groups.Count == 0 ? 0 : Columns * Columns));
    }

    internal int Columns => _normal.Columns;
    internal int WorkspaceLength { get; }

    /// <summary>Keeps the measurements of the given rows. A mean with one value per entry must hold the same rows.</summary>
    internal MultivariateNormalNode SelectRows(int[] rows) =>
        new(_normal, [.. rows.SelectMany(row => _data.Skip(row * Columns).Take(Columns))]);

    // Subtract first to preserve small differences. Opposite signs can overflow before division by a large scale.
    private static double Standardize(double value, double mean, double scale)
    {
        var difference = value - mean;
        return double.IsFinite(difference) ? difference / scale : value / scale - mean / scale;
    }

    internal void Forward(ReadOnlySpan<double> mean, ReadOnlySpan<double> parameters, Span<double> work, Span<double> terms)
    {
        terms.Clear(); // Rows with no measurements have density one.
        var lower = work[..(Columns * Columns)];
        var whitened = work[_normal.WorkspaceLength..];
        foreach (var (columns, rows) in _patterns)
        {
            if (!_normal.TryFactor(parameters, columns, lower))
            {
                terms.Fill(double.NaN);
                return;
            }

            var n = columns.Length;
            var constant = -0.5 * n * Math.Log(2 * Math.PI);
            for (var i = 0; i < n; i++)
            {
                constant -= Math.Log(lower[i * n + i]);
                if (_normal.Factors == 0)
                {
                    constant -= Math.Log(parameters[columns[i]]);
                }
            }

            foreach (var row in rows)
            {
                var z = whitened.Slice(row * Columns, n);
                for (var i = 0; i < n; i++)
                {
                    var column = columns[i];
                    var value = _data[row * Columns + column];
                    var location = mean[_normal.MeanIndex(row, column)];
                    z[i] = _normal.Factors == 0 ? Standardize(value, location, parameters[column]) : value - location;
                }

                GaussianProcessFactor.SolveLower(lower, z, z);
                var term = constant;
                foreach (var value in z)
                {
                    term -= 0.5 * value * value;
                }

                terms[row] = term;
            }
        }
    }

    internal void Reverse(ReadOnlySpan<double> mean, ReadOnlySpan<double> parameters, ReadOnlySpan<double> work,
        ReadOnlySpan<double> upstream, Span<double> scratch, Span<double> dm, Span<double> dp)
    {
        var whitened = work[_normal.WorkspaceLength..];
        foreach (var (columns, rows) in _patterns)
        {
            var n = columns.Length;
            var lower = work[..(n * n)];
            if (n != Columns)
            {
                var subset = scratch.Slice(_normal.WorkspaceLength, n * n);
                _normal.TryFactor(parameters, columns, subset);
                lower = subset;
            }

            // For residual r and covariance K, alpha = K^-1 r. The derivative for the mean is alpha.
            // Twice the covariance derivative is alpha alphaᵀ − K^-1 (Rasmussen and Williams, 2006, eq. 5.9).
            var alpha = scratch.Slice(n * n, n);
            var score = scratch[..(n * n)];
            score.Clear();
            var weight = 0.0;
            foreach (var row in rows)
            {
                whitened.Slice(row * Columns, n).CopyTo(alpha);
                GaussianProcessFactor.SolveTranspose(lower, alpha);
                var w = upstream[row];
                weight += w;
                for (var i = 0; i < n; i++)
                {
                    var column = columns[i];
                    var index = _normal.MeanIndex(row, column);
                    var scale = _normal.Factors == 0 ? parameters[column] : 1;
                    if (!dm.IsEmpty)
                    {
                        dm[index] += w * alpha[i] / scale;
                    }

                    if (dp.IsEmpty)
                    {
                        continue;
                    }

                    if (_normal.Factors == 0)
                    {
                        var residual = Standardize(_data[row * Columns + column], mean[index], scale);
                        dp[column] += w * (alpha[i] * residual - 1) / scale;
                    }

                    for (var j = 0; j <= i; j++)
                    {
                        score[i * n + j] += w * alpha[i] * alpha[j];
                    }
                }
            }

            if (!dp.IsEmpty && rows.Length > 0)
            {
                AccumulateCovariance(parameters, columns, lower, weight, score, alpha, dp);
            }
        }
    }

    private void AccumulateCovariance(ReadOnlySpan<double> parameters, int[] columns, ReadOnlySpan<double> lower,
        double weight, ReadOnlySpan<double> score, Span<double> inverseColumn, Span<double> dp)
    {
        var n = columns.Length;
        var factors = _normal.Factors;
        for (var j = 0; j < n; j++)
        {
            // Solve for one column of K^-1 at a time, once per set of observed measurements.
            inverseColumn.Clear();
            inverseColumn[j] = 1;
            GaussianProcessFactor.SolveLower(lower, inverseColumn, inverseColumn);
            GaussianProcessFactor.SolveTranspose(lower, inverseColumn);
            for (var i = j; i < n; i++)
            {
                var a = columns[i];
                var b = columns[j];
                var value = score[i * n + j] - weight * inverseColumn[i];
                if (factors == 0)
                {
                    if (i != j)
                    {
                        dp[Columns + MultivariateNormal.Pair(a, b)] += value;
                    }

                    continue;
                }

                // K = B Bᵀ + diag(v). Each off-diagonal pair contributes to two rows of B.
                if (i == j)
                {
                    dp[a] += 0.5 * value;
                }

                for (var k = 0; k < factors; k++)
                {
                    var left = Columns + a * factors + k;
                    var right = Columns + b * factors + k;
                    dp[left] += value * parameters[right];
                    if (i != j)
                    {
                        dp[right] += value * parameters[left];
                    }
                }
            }
        }
    }
}
