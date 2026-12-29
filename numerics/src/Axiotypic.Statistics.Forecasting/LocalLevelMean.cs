// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

// Keep the first moment through prediction, aggregation and interval construction.
// A changing level has unit weight. For a constant level keep the weight explicitly,
// since rounding an intermediate average can discard a later cancellation.
internal struct LocalLevelMean
{
    private ExactProductSum _moment;
    private ExactProductSum _weight;

    internal LocalLevelMean(double initial)
    {
        this = default;
        _moment.AddProduct(initial, 1);
    }

    internal void AddReading(double reading, double priorVariance, double measurementVariance)
    {
        // Multiply all precisions by P0 R. The initial level has weight R and
        // every new reading has weight P0. A diffuse first reading has P0 = R.
        if (_weight.Sign == 0)
        {
            _moment.Multiply(measurementVariance);
            _weight.AddProduct(measurementVariance, 1);
        }

        _moment.AddProduct(reading, priorVariance);
        _weight.AddProduct(priorVariance, 1);
    }

    internal readonly double Residual(double reading, int shift, out ExactProductSum difference)
    {
        difference = _moment;
        difference.Multiply(-1);
        if (_weight.Sign == 0)
        {
            difference.AddProduct(reading, 1);
        }
        else
        {
            var term = _weight;
            term.Multiply(reading);
            difference.Add(term);
        }

        // Change units before rounding. The difference itself can overflow.
        var scaled = difference;
        scaled.Multiply(1, shift);
        return _weight.Sign == 0 ? scaled.GetSum() : scaled.GetSum(_weight);
    }

    internal void Move(double reading, Scaled change, bool conditionNoise, ExactProductSum difference,
        Scaled prediction, double noise)
    {
        // The shared solve returns the conditional mean d of the chosen error.
        // Its equation is (P + R)d = V(y - m), where V is P or R. Refine d
        // with the remainder of that equation using the unrounded difference.
        // Otherwise a sign change can expose digits lost in the scaled residual.
        var component = conditionNoise ? new Scaled(noise, 0) : prediction;
        difference.Multiply(component.Value, component.Exponent);
        difference.AddProduct(-change.Value, prediction.Value, change.Exponent + prediction.Exponent);
        difference.AddProduct(-change.Value, noise, change.Exponent);

        if (conditionNoise)
        {
            _moment = default;
            _moment.AddProduct(reading, 1);
        }

        var sign = conditionNoise ? -1 : 1;
        _moment.AddProduct(sign * change.Value, 1, change.Exponent);
        if (difference.Sign != 0)
        {
            var innovation = new ExactProductSum();
            innovation.AddProduct(prediction.Value, 1, prediction.Exponent);
            innovation.AddProduct(noise, 1);
            // Keep subnormal corrections until after multiplying by the horizon.
            var shift = difference.MagnitudeExponent - innovation.MagnitudeExponent < -990 ? 128 : 0;
            difference.Multiply(sign, shift);
            _moment.AddProduct(difference.GetSum(innovation), 1, -shift);
        }
    }

    internal readonly double Evaluate(int periods, double quantile = 0, double error = 1, int exponent = 0)
    {
        var result = _moment;
        result.Multiply(periods);
        if (_weight.Sign == 0)
        {
            result.AddProduct(quantile, error, exponent);
            return result.GetSum();
        }

        var adjustment = _weight;
        adjustment.Multiply(quantile, exponent);
        adjustment.Multiply(error);
        result.Add(adjustment);
        return result.GetSum(_weight);
    }
}
