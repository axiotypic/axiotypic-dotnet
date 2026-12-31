// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>
/// Repeats the last season. A season of one period repeats the last value.
/// </summary>
/// <remarks>
/// The range treats each part of the season as a separate random walk: from one season to the next, it takes a step that
/// is normal with a mean of zero and variance s². Then k seasons ahead the error is the sum of k steps, with variance
/// k s². These are the ranges of the naive and seasonal naive methods in Hyndman and Athanasopoulos, Forecasting:
/// Principles and Practice, third edition, section 5.5, https://otexts.com/fpp3/prediction-intervals.html.
/// <para>
/// The estimate of s² is the mean of the squared past steps. No mean is estimated, so with n steps the error divided by
/// its standard error has a Student t distribution with n degrees of freedom. That is exact under the assumption, for
/// any n. The book uses the normal distribution, which is too narrow for a short history.
/// </para>
/// <para>
/// A change over a gap of g seasons is the sum of g steps, so its square divided by g has the mean s² too. Changes over
/// gaps that do not overlap are independent, so each still counts as one degree of freedom.
/// </para>
/// </remarks>
internal sealed class LastSeasonForecaster(string name, int season) : Forecaster(name)
{
    protected override ForecastModel FitCore(ReadOnlySpan<double> history) => Start(history);

    internal Model Start(ReadOnlySpan<double> history)
    {
        // Refuse an impossible season before allocating a slot for each part.
        if (history.Length <= season)
        {
            throw NoChange();
        }

        var model = new Model(season);
        foreach (var value in history)
        {
            model.Append(value);
        }

        if (!model.HasChange)
        {
            throw NoChange();
        }

        var missing = model.MissingPart();
        if (missing >= 0)
        {
            throw new ArgumentException(
                $"Part {missing + 1} of the season that follows the history has no known value in it.", nameof(history));
        }

        return model;

        ArgumentException NoChange() => new(
            season == 1
                ? "The history needs at least two known values, because the range comes from their changes."
                : $"The history needs at least one change over a season of {season} periods, because the range "
                    + $"comes from those changes. That takes {season + 1L} periods or more, with known values.",
            nameof(history));
    }

    // A backtest owns its fitted model and adds one row between forecasts. A model returned to a caller never changes.
    internal sealed class Model(int season) : ForecastModel
    {
        private readonly double[] _last = new double[season];
        private readonly int[] _rows = new int[season];
        private int _length;
        private int _steps;
        private StudentTQuantile? _quantile;
        private int _exponent;
        private double _sum;
        private double _correction;

        internal bool HasChange => _steps > 0;

        internal void Append(double value)
        {
            var part = _length % season;
            _length++;
            if (double.IsNaN(value))
            {
                return;
            }

            // Row numbers start at one. Zero means we have yet to see this part of the season.
            if (_rows[part] != 0)
            {
                AddChange(value, _last[part], (_length - _rows[part]) / season);
            }

            _last[part] = value;
            _rows[part] = _length;
        }

        private void AddChange(double value, double earlier, int gap)
        {
            _steps++;
            _quantile = null;
            if (value == earlier)
            {
                return;
            }

            // Halving loses nothing when the difference is too large for a double.
            var difference = value - earlier;
            var change = double.IsFinite(difference)
                ? new Scaled(difference, 0)
                : new Scaled(0.5 * value - 0.5 * earlier, 1);

            // Keep the largest change between 1 and 2 in magnitude before squaring. Move the rounding correction
            // into the same units as the sum so many small changes still count after a large one.
            var power = change.Exponent + Math.ILogB(change.Value);
            if (_sum == 0 || power > _exponent)
            {
                var shift = 2 * (_exponent - power);
                _sum = Math.ScaleB(_sum, shift);
                _correction = Math.ScaleB(_correction, shift);
                _exponent = power;
            }

            var scaled = change.Restore(-_exponent);
            FloatingPointSummation<double>.AddNeumaier(ref _sum, ref _correction, scaled * scaled / gap);
        }

        // Count parts in forecast order, starting with the period after the last row.
        private int Part(int index) => (int)(((long)_length + index) % season);

        internal int MissingPart()
        {
            for (var i = 0; i < season; i++)
            {
                if (_rows[Part(i)] == 0)
                {
                    return i;
                }
            }

            return -1;
        }

        protected override Forecast ForecastCore(int horizon)
        {
            var step = new Scaled(Math.Sqrt((_sum + _correction) / _steps), _exponent);
            var quantile = _quantile ??= new StudentTQuantile(_steps);
            var total = new ExactProductSum();
            var variance = new NeumaierSum<double>();
            for (var i = 0; i < Math.Min(season, horizon); i++)
            {
                var part = Part(i);
                double count = ((horizon - 1 - i) / season) + 1;
                total.AddProduct(_last[part], count);

                // Each missed step moves all n forecasts of this part. Future steps move n, n - 1, ... , 1 of
                // them. Independent steps contribute their squared counts to the variance of the total.
                variance.Add(count * count * Gaps(part) + count * (count + 1) * (2 * count + 1) / 6);
            }

            var point = total.GetSum();
            if (!double.IsFinite(point))
            {
                throw new OverflowException("The forecast total is too large for a double.");
            }

            var periods = new ForecastValue[horizon];
            for (var i = 0; i < horizon; i++)
            {
                var part = Part(i);
                periods[i] = Create(_last[part], Gaps(part) + (i / season) + 1);
            }

            return new Forecast(Create(point, variance.GetSum()), periods);

            double Gaps(int part) => (_length - _rows[part]) / season;

            ForecastValue Create(double value, double factor) =>
                ForecastValue.FromStudentT(value, step with { Value = step.Value * Math.Sqrt(factor) }, quantile);
        }
    }
}
