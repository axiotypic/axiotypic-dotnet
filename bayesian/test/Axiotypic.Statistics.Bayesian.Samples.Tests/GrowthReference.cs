// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Exact answers for the growth sample, as sums over a grid. Uses no code from the sample or the model library.</summary>
/// <remarks>
/// The final height has a normal prior and enters the curve as a factor, so its integral has a closed form. The two readings
/// on a day enter through their average and their difference. That leaves a grid over at most five numbers.
/// </remarks>
internal sealed class GrowthReference
{
    private const int Days = 16, Ahead = 8;
    private static readonly double[] s_ahead = [10, 22, 34, 46, 58, 65, 75, 90];

    // The mean and precision of the prior for the final height.
    private const double PriorMean = 110, PriorPrecision = 1.0 / 900;

    /// <summary>The truth of the final height, midpoint, time scale and noise, then of the heights to predict.</summary>
    public static double[] Truth { get; } = [100, 30, 8, 2, .. s_ahead.Select(Height)];

    /// <summary>The true average height, with the ten centimeters that the plants lose in the dry spell.</summary>
    public static double Height(double day) => (100 * Logistic((day - 30) / 8)) - (10 * Logistic((day - 20) / 3));

    /// <summary>The posterior mean, standard deviation and probability below the truth for one quantity.</summary>
    internal readonly record struct Answer(double Mean, double Sd, double Below);

    /// <summary>The integration points. Each axis has equal steps. All but the midpoint are logarithms.</summary>
    internal sealed record Grid(double[] Midpoint, double[] Scale, double[] Noise, double[] Size, double[] Length)
    {
        public static Grid WithGap { get; } = new(
            Axis(14, 62, 0.5), Axis(1.2, 3.8, 0.056), Axis(-0.4, 1.8, 0.17),
            Axis(Math.Log(1.5) - 2.46, Math.Log(5) + 2.46, 0.36), Axis(Math.Log(15) - 2.46, Math.Log(15) + 2.46, 0.36));

        public static Grid WithoutGap { get; } = new(
            Axis(22, 42, 0.14), Axis(1.4, 3, 0.017), Axis(-0.4, 2.2, 0.084), [double.NegativeInfinity], [0]);

        private static double[] Axis(double lower, double upper, double step) =>
            [.. Enumerable.Range(0, (int)Math.Ceiling((upper - lower) / step)).Select(i => lower + ((i + 0.5) * step))];
    }

    /// <summary>Integrates for several datasets and several priors on the size of the gap, which share the same matrices.</summary>
    /// <param name="datasets">For each dataset, two readings on each of 16 days, in order.</param>
    /// <param name="sizes">The prior median of each gap. A grid without a gap ignores the value.</param>
    /// <param name="grid">The integration points.</param>
    /// <param name="squareSize">False makes a deliberate mistake: it uses the size of the gap as its variance.</param>
    /// <returns>The answers by prior, dataset and quantity.</returns>
    public static Answer[][][] Integrate(double[][] datasets, double[] sizes, Grid grid, bool squareSize = true)
    {
        var averages = datasets.Select(y => Enumerable.Range(0, Days).Select(i => (y[2 * i] + y[(2 * i) + 1]) / 2).ToArray()).ToArray();
        double[] within = [.. datasets.Select(y => Enumerable.Range(0, Days).Sum(i => Math.Pow(y[2 * i] - y[(2 * i) + 1], 2) / 2))];
        var shapes = (from m in grid.Midpoint
                      from s in grid.Scale
                      let scale = Math.Exp(s)
                      select (
                          At: Enumerable.Range(0, Days).Select(i => Logistic(((4 * i) - m) / scale)).ToArray(),
                          Ahead: s_ahead.Select(day => Logistic((day - m) / scale)).ToArray(),
                          LogPrior: LogNormal(m, 35, 10) + LogNormal(s, Math.Log(10), 0.5))).ToArray();
        var outer = (from n in Enumerable.Range(0, grid.Noise.Length)
                     from s in Enumerable.Range(0, grid.Size.Length)
                     from l in Enumerable.Range(0, grid.Length.Length)
                     select (noise: grid.Noise[n], size: grid.Size[s], length: grid.Length[l], At: (n, s, l))).ToArray();
        var totals = new Sums[sizes.Length][];
        for (var p = 0; p < sizes.Length; p++)
        {
            totals[p] = [.. datasets.Select(_ => new Sums(grid))];
        }

        Parallel.ForEach(outer, cell =>
        {
            var variance = squareSize ? Math.Exp(2 * cell.size) : Math.Exp(cell.size);
            var noise = Math.Exp(cell.noise);
            var factor = new Factor(variance, Math.Exp(cell.length), noise * noise / 2);
            var y = averages.Select(factor.Solve).ToArray();
            var u = new double[shapes.Length][];
            for (var i = 0; i < shapes.Length; i++)
            {
                u[i] = factor.Solve(shapes[i].At);
            }

            // The half-normal prior of the noise, with the derivative that its logarithm needs.
            var common = cell.noise - (noise * noise / 50) - factor.HalfLogDeterminant - (Days * cell.noise);
            for (var d = 0; d < datasets.Length; d++)
            {
                var logs = new double[shapes.Length];
                var constant = common - (within[d] / (2 * noise * noise)) - (Dot(y[d], y[d]) / 2);
                for (var i = 0; i < shapes.Length; i++)
                {
                    var precision = PriorPrecision + Dot(u[i], u[i]);
                    var weighted = (PriorMean * PriorPrecision) + Dot(u[i], y[d]);
                    logs[i] = constant + shapes[i].LogPrior + (weighted * weighted / precision / 2) - (Math.Log(precision) / 2);
                }

                var top = logs.Max();
                for (var p = 0; p < sizes.Length; p++)
                {
                    var prior = double.IsFinite(cell.size)
                        ? LogNormal(cell.size, Math.Log(sizes[p]), 0.5) + LogNormal(cell.length, Math.Log(15), 0.5) : 0;
                    totals[p][d].Prepare(top + prior);
                }

                if (sizes.Select((_, p) => totals[p][d]).All(sum => top < sum.Highest - 30))
                {
                    continue;
                }

                var local = new Local(grid);
                var pull = factor.Queries.Select(query => Dot(query, y[d])).ToArray();
                for (var i = 0; i < shapes.Length; i++)
                {
                    if (logs[i] < top - 25)
                    {
                        continue;
                    }

                    var weight = Math.Exp(logs[i] - top);
                    var precision = PriorPrecision + Dot(u[i], u[i]);
                    var final = ((PriorMean * PriorPrecision) + Dot(u[i], y[d])) / precision;
                    local.AddNormal(0, weight, final, 1 / precision, Truth[0]);
                    local.AddShape(weight, i);
                    for (var q = 0; q < Ahead; q++)
                    {
                        // Condition the gap at the new day on the readings, then average over the final height.
                        var slope = shapes[i].Ahead[q] - Dot(factor.Queries[q], u[i]);
                        local.AddNormal(q + 1, weight, (slope * final) + pull[q], factor.Remaining[q] + (slope * slope / precision), Truth[q + 4]);
                    }
                }

                for (var p = 0; p < sizes.Length; p++)
                {
                    var prior = double.IsFinite(cell.size)
                        ? LogNormal(cell.size, Math.Log(sizes[p]), 0.5) + LogNormal(cell.length, Math.Log(15), 0.5) : 0;
                    totals[p][d].Add(local, top + prior, cell.At);
                }
            }
        });
        return [.. totals.Select(row => row.Select(sum => sum.Answers()).ToArray())];
    }

    /// <summary>The log density of a dataset at one point, for a check against SciPy.</summary>
    public static double LogDensity(double[] y, double midpoint, double scale, double noise, double size, double length)
    {
        var factor = new Factor(size * size, length, noise * noise / 2);
        var average = factor.Solve([.. Enumerable.Range(0, Days).Select(i => (y[2 * i] + y[(2 * i) + 1]) / 2)]);
        var shape = factor.Solve([.. Enumerable.Range(0, Days).Select(i => Logistic(((4 * i) - midpoint) / scale))]);
        var within = Enumerable.Range(0, Days).Sum(i => Math.Pow(y[2 * i] - y[(2 * i) + 1], 2) / 2);
        var precision = PriorPrecision + Dot(shape, shape);
        var weighted = (PriorMean * PriorPrecision) + Dot(shape, average);

        // Changing from two readings to their average and difference has a determinant of one for each day.
        return (Math.Log(PriorPrecision / precision) / 2) + (weighted * weighted / precision / 2)
            - (PriorMean * PriorMean * PriorPrecision / 2) - (Dot(average, average) / 2) - factor.HalfLogDeterminant
            - (Days * Math.Log(2 * Math.PI)) - (Days * Math.Log(noise * Math.Sqrt(2))) - (within / (2 * noise * noise));
    }

    private static double Logistic(double x) => 1 / (1 + Math.Exp(-x));

    private static double LogNormal(double x, double mean, double sd) => -(x - mean) * (x - mean) / (2 * sd * sd);

    private static double Dot(double[] a, double[] b)
    {
        var sum = 0.0;
        for (var i = 0; i < a.Length; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }

    // The Cholesky factor of the covariance of the 16 averages, and what the gap at each new day shares with them.
    private sealed class Factor
    {
        private readonly double[][] _lower = new double[Days][];

        public Factor(double variance, double length, double noise)
        {
            double Kernel(double distance) => variance == 0 ? 0 : variance * Math.Exp(-distance * distance / (2 * length * length));
            for (var i = 0; i < Days; i++)
            {
                _lower[i] = new double[i + 1];
                for (var j = 0; j <= i; j++)
                {
                    var rest = Kernel(4 * (i - j)) + (i == j ? noise : 0);
                    for (var k = 0; k < j; k++)
                    {
                        rest -= _lower[i][k] * _lower[j][k];
                    }

                    _lower[i][j] = i == j ? Math.Sqrt(rest) : rest / _lower[j][j];
                }

                HalfLogDeterminant += Math.Log(_lower[i][i]);
            }

            Queries = [.. s_ahead.Select(day => Solve([.. Enumerable.Range(0, Days).Select(i => Kernel(day - (4 * i)))]))];
            Remaining = [.. Queries.Select(query => variance - Dot(query, query))];
        }

        public double HalfLogDeterminant { get; }

        public double[][] Queries { get; }

        public double[] Remaining { get; }

        public double[] Solve(double[] right)
        {
            var x = new double[Days];
            for (var i = 0; i < Days; i++)
            {
                var rest = right[i];
                var row = _lower[i];
                for (var j = 0; j < i; j++)
                {
                    rest -= row[j] * x[j];
                }

                x[i] = rest / row[i];
            }

            return x;
        }
    }

    // Sums over the midpoint and time scale for one matrix. The first normal quantity is the final height.
    private sealed class Local(Grid grid)
    {
        public double Mass { get; private set; }

        public double[] First { get; } = new double[Ahead + 1];

        public double[] Second { get; } = new double[Ahead + 1];

        public double[] Below { get; } = new double[Ahead + 1];

        public double[] Midpoint { get; } = new double[grid.Midpoint.Length];

        public double[] Scale { get; } = new double[grid.Scale.Length];

        public void AddNormal(int quantity, double weight, double mean, double variance, double truth)
        {
            First[quantity] += weight * mean;
            Second[quantity] += weight * ((mean * mean) + variance);
            Below[quantity] += weight * NormalCdf((truth - mean) / Math.Sqrt(variance));
        }

        public void AddShape(double weight, int index)
        {
            Mass += weight;
            Midpoint[index / Scale.Length] += weight;
            Scale[index % Scale.Length] += weight;
        }

        // Formula 7.1.26 in Abramowitz and Stegun, for the error function. Its error is at most 1.5e-7.
        private static double NormalCdf(double z)
        {
            var x = Math.Abs(z) / Math.Sqrt(2);
            var t = 1 / (1 + (0.3275911 * x));
            var tail = t * (0.254829592 + (t * (-0.284496736 + (t * (1.421413741 + (t * (-1.453152027 + (t * 1.061405429)))))))) * Math.Exp(-x * x) / 2;
            return z < 0 ? tail : 1 - tail;
        }
    }

    private sealed class Sums(Grid grid)
    {
        private readonly Lock _lock = new();
        private readonly double[] _first = new double[Ahead + 1], _second = new double[Ahead + 1], _below = new double[Ahead + 1];
        private readonly double[] _midpoint = new double[grid.Midpoint.Length], _scale = new double[grid.Scale.Length], _noise = new double[grid.Noise.Length];
        private readonly double[] _size = new double[grid.Size.Length], _length = new double[grid.Length.Length];
        private double _reference = double.NaN;

        public double Highest { get; private set; } = double.NegativeInfinity;

        public void Prepare(double log)
        {
            lock (_lock)
            {
                Highest = Math.Max(Highest, log);
            }
        }

        public void Add(Local local, double log, (int Noise, int Size, int Length) at)
        {
            lock (_lock)
            {
                _reference = double.IsNaN(_reference) ? log : _reference;
                var weight = Math.Exp(log - _reference);
                for (var i = 0; i <= Ahead; i++)
                {
                    _first[i] += weight * local.First[i];
                    _second[i] += weight * local.Second[i];
                    _below[i] += weight * local.Below[i];
                }

                Accumulate(_midpoint, local.Midpoint, weight);
                Accumulate(_scale, local.Scale, weight);
                _noise[at.Noise] += weight * local.Mass;
                _size[at.Size] += weight * local.Mass;
                _length[at.Length] += weight * local.Mass;
            }
        }

        public Answer[] Answers()
        {
            var mass = _noise.Sum();
            foreach (var weights in new[] { _midpoint, _scale, _noise, _size, _length }.Where(weights => weights.Length > 1))
            {
                // Mass at an edge means that the grid is too short. An axis with one point has no edges.
                Assert.True(weights[0] + weights[^1] < 1e-4 * mass, "The grid leaves out part of the posterior.");
            }

            Answer Normal(int i) => new(_first[i] / mass, Math.Sqrt((_second[i] / mass) - Math.Pow(_first[i] / mass, 2)), _below[i] / mass);
            return [Normal(0), Marginal(grid.Midpoint, _midpoint, x => x, Truth[1]),
                Marginal(grid.Scale, _scale, Math.Exp, Math.Log(Truth[2])), Marginal(grid.Noise, _noise, Math.Exp, Math.Log(Truth[3])),
                .. Enumerable.Range(1, Ahead).Select(Normal)];
        }

        private static void Accumulate(double[] total, double[] part, double weight)
        {
            for (var i = 0; i < total.Length; i++)
            {
                total[i] += weight * part[i];
            }
        }

        private static Answer Marginal(double[] points, double[] weights, Func<double, double> value, double truth)
        {
            var mass = weights.Sum();
            var mean = points.Zip(weights, (x, w) => value(x) * w).Sum() / mass;
            var square = points.Zip(weights, (x, w) => value(x) * value(x) * w).Sum() / mass;
            var step = points[1] - points[0];
            var below = points.Zip(weights, (x, w) => w * Math.Clamp(((truth - x) / step) + 0.5, 0, 1)).Sum() / mass;
            return new(mean, Math.Sqrt(square - (mean * mean)), below);
        }
    }
}
