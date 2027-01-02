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
    private readonly double[] _real;
    private readonly double[] _imaginary;
    private readonly int _length;
    private readonly bool _isFinite;

    // The power of two that each part was divided by, or null if every deviation of that part is zero.
    private readonly int? _realExponent;
    private readonly int? _imaginaryExponent;

    public ComplexDeviations(ReadOnlySpan<Complex> values, Complex? mean)
    {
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
        for (var i = 0; i < _length; i++)
        {
            // Subtracting before multiplying keeps the digits when the two parts are close in size.
            var real = _real[i] * realScale;
            var imaginary = _imaginary[i] * imaginaryScale;
            squares.Add((real - imaginary) * (real + imaginary));

            // The product can fit even when one square is too large and the other rounds to zero. It uses the scales
            // of the two parts, not the common one.
            products.Add(_real[i] * _imaginary[i]);
        }

        return new Complex(
            Math.ScaleB(squares.GetSum() / divisor, 2 * exponent),
            Math.ScaleB(2 * products.GetSum() / divisor, (_realExponent ?? 0) + (_imaginaryExponent ?? 0)));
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
