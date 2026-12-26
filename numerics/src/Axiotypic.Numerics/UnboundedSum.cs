// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Keeps a second sum from left to right for use when a subtotal overflows. Scaling can round the smallest
/// values to zero, so use this sum only when the ordinary sum fails.
/// </summary>
internal struct UnboundedSum<T> where T : struct, IFloatingPointIeee754<T>
{
    // No sum has 2^64 values.
    private const double Scale = 18446744073709551616.0;

    private double _scaled;
    private WideDecimalSum? _wide;

    private static bool IsWide => typeof(T) == typeof(Decimal64) || typeof(T) == typeof(Decimal128);

    public void Add(T value)
    {
        if (IsWide)
        {
            (_wide ??= new WideDecimalSum()).Add(value);
            return;
        }

        _scaled += double.CreateTruncating(value) * (1.0 / Scale);
    }

    public readonly T Total => _wide is null ? T.CreateTruncating(_scaled * Scale) : _wide.Total();

    // Keep this state out of the accumulator for the common binary types.
    private sealed class WideDecimalSum
    {
        private T _remainder;
        private Int128 _multiples;

        public void Add(T value)
        {
            // A finite Decimal64 or Decimal128 can exceed the range of double. Count whole multiples of the
            // largest finite value separately. Subtract it from the larger addend, which is at least half its
            // size and has the same sign, so the subtraction is exact.
            var next = _remainder + value;
            if (T.IsInfinity(next) && T.IsFinite(_remainder) && T.IsFinite(value))
            {
                var limit = T.CopySign(T.BitDecrement(T.PositiveInfinity), next);
                _multiples += T.IsNegative(next) ? -1 : 1;
                next = T.Abs(_remainder) >= T.Abs(value)
                    ? (_remainder - limit) + value
                    : (value - limit) + _remainder;
            }
            else if (_multiples != 0 && T.IsFinite(next) && T.IsNegative(next) != (_multiples < 0))
            {
                // Cancel a multiple as soon as possible, before a small term can disappear beside it.
                next -= T.CopySign(T.BitDecrement(T.PositiveInfinity), next);
                _multiples += _multiples < 0 ? 1 : -1;
            }

            _remainder = next;
        }

        public T Total()
        {
            if (_multiples == 0 || !T.IsFinite(_remainder))
            {
                return _remainder;
            }

            // The remainder has the same sign as any multiples left.
            var sign = _multiples < 0 ? T.NegativeInfinity : T.PositiveInfinity;
            return Int128.Abs(_multiples) == 1
                ? _remainder + T.CopySign(T.BitDecrement(T.PositiveInfinity), sign)
                : sign;
        }
    }
}
