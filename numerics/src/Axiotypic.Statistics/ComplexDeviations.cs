// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// The distances of complex values from their mean, or from a supplied center. The real and imaginary parts are each
/// divided by their own power of two, so that no square or product leaves the range of a <see cref="double"/>.
/// </summary>
internal readonly ref struct ComplexDeviations : IDisposable
{
    // Below this share of its largest possible size, a part of the pseudo-variance is calculated exactly. The products
    // round before they are added, and scaling can make what should cancel too large or what should remain zero.
    private const double SmallestShare = 1.0 / (1 << 20);

    private readonly ReadOnlySpan<Complex> _values;
    private readonly Complex? _mean;
    private readonly double[] _real;
    private readonly double[] _imaginary;
    private readonly int _length;
    private readonly bool _isFinite;

    // The power of two that each part was divided by, or null if every deviation of that part is zero.
    private readonly int? _realExponent;
    private readonly int? _imaginaryExponent;

    public ComplexDeviations(ReadOnlySpan<Complex> values, Complex? mean)
    {
        _values = values;
        _mean = mean;
        _length = values.Length;
        _real = ArrayPool<double>.Shared.Rent(_length);
        _imaginary = ArrayPool<double>.Shared.Rent(_length);
        _isFinite = mean is not { } center || Complex.IsFinite(center);

        for (var i = 0; i < values.Length; i++)
        {
            _real[i] = values[i].Real;
            _imaginary[i] = values[i].Imaginary;
            _isFinite &= Complex.IsFinite(values[i]);
        }

        if (_isFinite)
        {
            _realExponent = Subtract(_real.AsSpan(0, _length), mean?.Real);
            _imaginaryExponent = Subtract(_imaginary.AsSpan(0, _length), mean?.Imaginary);
        }
    }

    /// <summary>Divides the sum of the squared magnitudes by <paramref name="divisor"/>.</summary>
    public double GetVariance(int divisor)
    {
        if (!_isFinite)
        {
            return double.NaN;
        }

        var (exponent, realScale, imaginaryScale) = GetCommonScale();
        var total = new NeumaierSum<double>();
        for (var i = 0; i < _length; i++)
        {
            var real = _real[i] * realScale;
            var imaginary = _imaginary[i] * imaginaryScale;
            total.Add(real * real);
            total.Add(imaginary * imaginary);
        }

        return Math.ScaleB(total.GetSum() / divisor, 2 * exponent);
    }

    /// <summary>Divides the sum of the squares, without conjugation, by <paramref name="divisor"/>.</summary>
    public Complex GetPseudoVariance(int divisor)
    {
        if (!_isFinite)
        {
            return Complex.NaN;
        }

        var (exponent, realScale, imaginaryScale) = GetCommonScale();
        var squares = new NeumaierSum<double>();
        var products = new NeumaierSum<double>();
        var magnitudes = 0.0;
        var realSquares = 0.0;
        var imaginarySquares = 0.0;
        for (var i = 0; i < _length; i++)
        {
            // Subtracting before multiplying keeps the digits when the two parts are close in size.
            var real = _real[i] * realScale;
            var imaginary = _imaginary[i] * imaginaryScale;
            squares.Add((real - imaginary) * (real + imaginary));
            magnitudes += (real * real) + (imaginary * imaginary);

            // The product can fit even when one square is too large and the other rounds to zero. It uses the scales
            // of the two parts, not the common one.
            products.Add(_real[i] * _imaginary[i]);
            realSquares += _real[i] * _real[i];
            imaginarySquares += _imaginary[i] * _imaginary[i];
        }

        // If one part has no spread, nothing cancels in the squares and every product is zero.
        var difference = squares.GetSum();
        var product = products.GetSum();
        if (_realExponent is { } realExponent && _imaginaryExponent is { } imaginaryExponent)
        {
            return Math.Abs(difference) < SmallestShare * magnitudes
                || Math.Abs(product) < SmallestShare * Math.Sqrt(realSquares * imaginarySquares)
                ? GetExactPseudoVariance(divisor)
                : new Complex(
                    Math.ScaleB(difference / divisor, 2 * exponent),
                    Math.ScaleB(2 * product / divisor, realExponent + imaginaryExponent));
        }

        return new Complex(Math.ScaleB(difference / divisor, 2 * exponent), 0.0);
    }

    /// <summary>Adds the products as whole numbers of units, and rounds each part of the result once.</summary>
    private Complex GetExactPseudoVariance(int divisor)
    {
        // A supplied center is the last element, so that the units are small enough for it too. Without one it is zero.
        var real = new double[_length + 1];
        var imaginary = new double[_length + 1];
        for (var i = 0; i < _length; i++)
        {
            real[i] = _values[i].Real;
            imaginary[i] = _values[i].Imaginary;
        }

        real[_length] = _mean?.Real ?? 0.0;
        imaginary[_length] = _mean?.Imaginary ?? 0.0;
        var realUnits = new ExactUnits<double>(real);
        var imaginaryUnits = new ExactUnits<double>(imaginary);
        var realCenter = realUnits.Count(real[_length]);
        var imaginaryCenter = imaginaryUnits.Count(imaginary[_length]);

        BigInteger sumX = 0, sumY = 0, sumXX = 0, sumYY = 0, sumXY = 0;
        for (var i = 0; i < _length; i++)
        {
            var x = realUnits.Count(real[i]) - realCenter;
            var y = imaginaryUnits.Count(imaginary[i]) - imaginaryCenter;
            sumX += x;
            sumY += y;
            sumXX += x * x;
            sumYY += y * y;
            sumXY += x * y;
        }

        // Without a supplied center these become n times the sums about the mean.
        var n = 1;
        if (_mean is null)
        {
            n = _length;
            sumXX = (n * sumXX) - (sumX * sumX);
            sumYY = (n * sumYY) - (sumY * sumY);
            sumXY = (n * sumXY) - (sumX * sumY);
        }

        var scaleX = realUnits.PerOne;
        var scaleY = imaginaryUnits.PerOne;
        var scale = scaleX * scaleY;
        var count = (BigInteger)n * divisor;
        return new Complex(
            ExactUnits.Divide((sumXX * scaleY * scaleY) - (sumYY * scaleX * scaleX), count * scale * scale),
            ExactUnits.Divide(2 * sumXY, count * scale));
    }

    public void Dispose()
    {
        ArrayPool<double>.Shared.Return(_real);
        ArrayPool<double>.Shared.Return(_imaginary);
    }

    // A part with no spread has no scale of its own. Counting it as 2⁰ would round the squares of a small part to zero.
    private (int Exponent, double RealScale, double ImaginaryScale) GetCommonScale()
    {
        var exponent = Math.Max(_realExponent ?? int.MinValue, _imaginaryExponent ?? int.MinValue);
        return exponent == int.MinValue
            ? (0, 0.0, 0.0)
            : (exponent, GetScale(_realExponent, exponent), GetScale(_imaginaryExponent, exponent));
    }

    private static double GetScale(int? exponent, int common)
    {
        return exponent is { } own ? Math.ScaleB(1.0, own - common) : 0.0;
    }

    /// <summary>Replaces finite values with their scaled distances from the center.</summary>
    /// <returns>The power of two that divides them, or <see langword="null"/> if every distance is zero.</returns>
    private static int? Subtract(Span<double> values, double? center)
    {
        if (center is { } supplied)
        {
            return Subtract(values, supplied);
        }

        var sample = new SampleCenter<double, double>(values);
        if (sample.IsConstant)
        {
            values.Clear();
            return null;
        }

        foreach (ref var value in values)
        {
            value = sample.GetDeviation(value);
        }

        return sample.Exponent;
    }

    private static int? Subtract(Span<double> values, double center)
    {
        // The distance between two finite values of opposite sign can overflow. Half of it cannot.
        var halvings = 0;
        var largest = GetLargestDistance(values, center, 1.0);
        if (double.IsPositiveInfinity(largest))
        {
            halvings = 1;
            largest = GetLargestDistance(values, center, 0.5);
        }

        if (largest == 0.0)
        {
            values.Clear();
            return null;
        }

        var scale = halvings == 0 ? 1.0 : 0.5;
        var exponent = Math.ILogB(largest);
        foreach (ref var value in values)
        {
            value = Math.ScaleB((value * scale) - (center * scale), -exponent);
        }

        return exponent + halvings;
    }

    private static double GetLargestDistance(ReadOnlySpan<double> values, double center, double scale)
    {
        var largest = 0.0;
        foreach (var value in values)
        {
            largest = Math.Max(largest, Math.Abs((value * scale) - (center * scale)));
        }

        return largest;
    }
}
