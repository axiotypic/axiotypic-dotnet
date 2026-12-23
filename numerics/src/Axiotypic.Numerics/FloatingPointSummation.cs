// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

// Shared streaming state keeps span and enumerable compensation rules identical.
internal struct FloatingPointSummation<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly SummationCompensation _method;
    private readonly T[]? _partials;
    private ulong _count;
    private T _sum;
    private T _correction;

    public FloatingPointSummation(SummationCompensation summation)
    {
        if ((uint)summation > (uint)SummationCompensation.KahanBabushkaNeumaier)
        {
            throw new ArgumentOutOfRangeException(nameof(summation), summation, "The summation method is unknown.");
        }
        _method = summation;
        _partials = summation == SummationCompensation.Pairwise ? new T[64] : null;
        _count = 0;
        _sum = T.Zero;
        _correction = T.Zero;
    }

    public void Add(T value)
    {
        if (_partials is not null)
        {
            if (_count == ulong.MaxValue)
            {
                throw new OverflowException("The sequence contains too many values.");
            }
            _sum = checked(_sum + value);
            var occupied = _count;
            var level = 0;
            while ((occupied & 1) != 0)
            {
                value = checked(_partials[level] + value);
                occupied >>= 1;
                level++;
            }
            _partials[level] = value;
            _count = checked(_count + 1);
            return;
        }

        if (_method == SummationCompensation.None)
        {
            _sum = checked(_sum + value);
            return;
        }

        if (_method == SummationCompensation.KahanBabushka)
        {
            var adjusted = value - _correction;
            var next = checked(_sum + adjusted);
            _correction = T.IsFinite(next) ? (next - _sum) - adjusted : T.Zero;
            _sum = next;
            return;
        }

        var nextSum = checked(_sum + value);
        // Compensation formulas contain infinity - infinity. Preserve ordinary IEEE
        // non-finite arithmetic instead of introducing NaN for a lone infinity.
        if (!T.IsFinite(nextSum))
        {
            _sum = nextSum;
            _correction = T.Zero;
            return;
        }
        _correction += RoundingError(_sum, value, nextSum);
        _sum = nextSum;
    }

    /// <summary>Gets a + b less its rounded value, exactly, when nothing overflows.</summary>
    public static T RoundingError(T a, T b, T sum)
        => T.Abs(a) >= T.Abs(b) ? (a - sum) + b : (b - sum) + a;

    public readonly T GetSum()
    {
        if (_partials is null)
        {
            return _method == SummationCompensation.KahanBabushkaNeumaier ? _sum + _correction : _sum;
        }
        var result = T.Zero;
        for (var level = _partials.Length - 1; level >= 0; level--)
        {
            if ((_count & (1UL << level)) != 0)
            {
                result = checked(result + _partials[level]);
            }
        }
        return ChooseSum(result, _sum);
    }

    // Takes a sum of separate parts, and the running sum of the same values from left to right. Two parts can overflow in
    // opposite directions, and their sum is NaN, which can mean that a value is missing. The running sum of finite values
    // is never NaN. But it can overflow before it meets an infinity of the other sign, so an infinite sum of parts stays
    // unless the running sum is finite.
    public static T ChooseSum(T parts, T running)
        => T.IsNaN(parts) || (T.IsInfinity(parts) && T.IsFinite(running)) ? running : parts;
}
