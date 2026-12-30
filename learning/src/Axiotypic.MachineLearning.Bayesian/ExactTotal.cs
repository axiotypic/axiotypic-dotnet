// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Bayesian;

// Adds weighted values without rounding, so large draws can cancel in any order and still leave a small one.
// CompensatedTotal keeps one rounded correction. With draws of 1e16, 1, 5e-40, -1 and -1e16 in that order, the
// correction holds 1 when 5e-40 arrives and loses it.
//
// The total is an integer in units of 2^-2148, the product of the two smallest positive doubles. Each long holds one
// digit in base 2^32, lowest first, and the spare bits hold the carries until the end.
internal ref struct ExactTotal
{
    // The largest product needs 2 x 2045 + 106 bits. Adding int.MaxValue of them needs 31 more, and one is for the sign.
    internal const int Length = 133;

    // A product adds less than 2^33 to a digit, so this many fit before the carries must move up.
    private const int AddsPerCarry = 1 << 29;

    private readonly Span<long> _digits;
    private int _adds;

    internal ExactTotal(Span<long> digits)
    {
        _digits = digits[..Length];
        _digits.Clear();
    }

    // Both numbers must be finite.
    internal void Add(double weight, double value)
    {
        var (left, leftShift) = Split(weight);
        var (right, rightShift) = Split(value);
        var high = Math.BigMul(left, right, out var low);
        var shift = leftShift + rightShift;
        var negative = double.IsNegative(weight) != double.IsNegative(value);
        AddBits(low, shift, negative);
        AddBits(high, shift + 64, negative);
        if (++_adds == AddsPerCarry)
        {
            Carry();
            _adds = 0;
        }
    }

    internal double DivideBy(double divisor)
    {
        Carry();
        // After the carries, only the last digit can be negative.
        var negative = _digits[^1] < 0;
        if (negative)
        {
            foreach (ref var digit in _digits)
            {
                digit = -digit;
            }

            Carry();
        }

        var top = _digits.LastIndexOfAnyExcept(0);
        if (top < 0)
        {
            return 0;
        }

        // Three digits hold at least 65 bits. Set the last bit if anything lies below them, so they round correctly.
        var first = Math.Max(top - 2, 0);
        UInt128 leading = 0;
        for (var i = top; i >= first; i--)
        {
            leading = (leading << 32) | (uint)_digits[i];
        }

        if (_digits[..first].ContainsAnyExcept(0))
        {
            leading |= 1;
        }

        var quotient = Math.ScaleB((double)leading / divisor, 32 * first - 2148);
        return negative ? -quotient : quotient;
    }

    // The magnitude is the integer times 2^(shift - 1074).
    private static (ulong Integer, int Shift) Split(double value)
    {
        var bits = BitConverter.DoubleToUInt64Bits(value);
        var exponent = (int)(bits >> 52) & 0x7FF;
        var fraction = bits & ((1UL << 52) - 1);
        return exponent == 0 ? (fraction, 0) : (fraction | (1UL << 52), exponent - 1);
    }

    private readonly void AddBits(ulong bits, int shift, bool negative)
    {
        var shifted = (UInt128)bits << (shift & 31);
        for (var i = shift >> 5; shifted != 0; i++)
        {
            var digit = (long)(uint)shifted;
            _digits[i] += negative ? -digit : digit;
            shifted >>= 32;
        }
    }

    private readonly void Carry()
    {
        for (var i = 0; i < Length - 1; i++)
        {
            _digits[i + 1] += _digits[i] >> 32;
            _digits[i] &= uint.MaxValue;
        }
    }
}
