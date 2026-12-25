// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Finds the reader of a number type.</summary>
/// <remarks>
/// The list is fixed. A type can support integer arithmetic and still not hold an amount, such as <c>char</c> or
/// <see cref="DateTime64"/>, and no conversion is known to be exact for a type that this library has not seen.
/// </remarks>
internal static class NumberReader
{
    private static readonly Dictionary<Type, object> _readers = CreateReaders();

    /// <summary>Gets every type that has a reader.</summary>
    public static IReadOnlyCollection<Type> Types => _readers.Keys;

    /// <summary>Returns the reader of a type, or null when a linear axis cannot place it.</summary>
    public static NumberReader<T>? Find<T>()
        where T : notnull
    {
        return (NumberReader<T>?)_readers.GetValueOrDefault(typeof(T));
    }

    private static Dictionary<Type, object> CreateReaders()
    {
        var readers = new Dictionary<Type, object>
        {
            [typeof(decimal)] = new DecimalReader(),
            [typeof(BigInteger)] = new IntegerReader<BigInteger>(),
        };
        AddInteger<sbyte>();
        AddInteger<byte>();
        AddInteger<short>();
        AddInteger<ushort>();
        AddInteger<int>();
        AddInteger<uint>();
        AddInteger<long>();
        AddInteger<ulong>();
        AddInteger<nint>();
        AddInteger<nuint>();
        AddInteger<Int128>();
        AddInteger<UInt128>();
        AddFloat<Half>(11, -24);
        AddFloat<BFloat16>(8, -133);
        AddFloat<float>(24, -149);
        AddFloat<double>(53, -1074);

        // The size of this type depends on the process.
        AddFloat<NFloat>(NFloat.Size == 8 ? 53 : 24, NFloat.Size == 8 ? -1074 : -149);
        return readers;

        void AddInteger<T>()
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            var reader = new IntegerReader<T>();
            readers.Add(typeof(T), reader);
            readers.Add(typeof(NaInt<T>), new NaReader<NaInt<T>, T>(reader));
        }

        void AddFloat<T>(int significandBits, int minExponent)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            var reader = new FloatReader<T>(significandBits, minExponent);
            readers.Add(typeof(T), reader);
            readers.Add(typeof(NaFloat<T>), new NaReader<NaFloat<T>, T>(reader));
        }
    }

    private sealed class IntegerReader<T> : NumberReader<T>
        where T : IBinaryInteger<T>
    {
        public override bool IsInteger => true;

        public override bool IsFinite(T value)
        {
            return true;
        }

        public override ExactNumber ToExact(T value)
        {
            return ExactNumber.FromInteger(BigInteger.CreateChecked(value));
        }

        public override T Round(ExactNumber value)
        {
            return T.CreateChecked(value.ToInteger());
        }

        public override ShortNumber ToShort(T value)
        {
            // Rounding cannot bring a larger integer below 2^53, so an integer below it was not rounded.
            var rounded = double.CreateSaturating(value);
            var integer = Int128.CreateSaturating(value);
            return new(
                Math.Abs(rounded) < 1L << 53 ? rounded : null,
                integer >= long.MinValue && integer <= ulong.MaxValue ? integer * ShortNumber.One : null);
        }
    }

    /// <param name="significandBits">The bits of a number, with the leading one.</param>
    /// <param name="minExponent">The power of two of the smallest number.</param>
    private sealed class FloatReader<T>(int significandBits, int minExponent) : NumberReader<T>
        where T : IFloatingPointIeee754<T>
    {
        public override bool IsInteger => false;

        public override bool IsFinite(T value)
        {
            return T.IsFinite(value);
        }

        public override ExactNumber ToExact(T value)
        {
            return ExactNumber.FromDouble(double.CreateChecked(value));
        }

        public override T Round(ExactNumber value)
        {
            // Rounding to a double first and then to a smaller type could move a tie the wrong way.
            var rounded = T.CreateChecked(value.ToFloat(significandBits, minExponent));
            return T.IsFinite(rounded)
                ? rounded
                : throw new OverflowException($"The value is too large for {typeof(T).Name}.");
        }

        public override ShortNumber ToShort(T value)
        {
            return new(double.CreateChecked(value), null);
        }
    }

    private sealed class DecimalReader : NumberReader<decimal>
    {
        public override bool IsInteger => false;

        public override bool IsFinite(decimal value)
        {
            return true;
        }

        public override ExactNumber ToExact(decimal value)
        {
            return ExactNumber.FromDecimal(value);
        }

        public override decimal Round(ExactNumber value)
        {
            return value.ToDecimal();
        }

        public override ShortNumber ToShort(decimal value)
        {
            // Adding this zero gives a value as many decimals as the zero has. A value with more keeps its own, and one that is
            // too large for so many gets fewer.
            var padded = value + new decimal(0, 0, 0, false, ShortNumber.Decimals);
            if (padded.Scale != ShortNumber.Decimals)
            {
                return default;
            }

            Span<int> parts = stackalloc int[4];
            decimal.GetBits(padded, parts);
            var count = new Int128((uint)parts[2], ((ulong)(uint)parts[1] << 32) | (uint)parts[0]);
            return new(null, decimal.IsNegative(value) ? -count : count);
        }
    }

    private sealed class NaReader<TNa, T>(NumberReader<T> inner) : NumberReader<TNa>
        where TNa : struct, INaNumber<TNa, T>
        where T : struct, INumber<T>, IMinMaxValue<T>
    {
        public override bool IsInteger => inner.IsInteger;

        public override bool IsFinite(TNa value)
        {
            return inner.IsFinite(value.Value);
        }

        public override ExactNumber ToExact(TNa value)
        {
            return inner.ToExact(value.Value);
        }

        public override TNa Round(ExactNumber value)
        {
            var rounded = inner.Round(value);
            try
            {
                return TNa.FromValue(rounded);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                // One integer of the inner type stands for a missing value.
                throw new OverflowException($"The type keeps the value {rounded} for a missing one.", exception);
            }
        }

        public override ShortNumber ToShort(TNa value)
        {
            return inner.ToShort(value.Value);
        }
    }
}

/// <summary>Reads the values of one number type without rounding them. Never give it a missing value.</summary>
internal abstract class NumberReader<T>
    where T : notnull
{
    /// <summary>Gets whether the type holds only whole numbers.</summary>
    public abstract bool IsInteger { get; }

    public abstract bool IsFinite(T value);

    /// <summary>Converts a finite value.</summary>
    public abstract ExactNumber ToExact(T value);

    /// <summary>Returns the nearest value of the type.</summary>
    /// <exception cref="OverflowException">The number is outside the range of the type.</exception>
    public abstract T Round(ExactNumber value);

    /// <summary>Finds the short forms of a finite value. It can miss one, because a scale works without any.</summary>
    public abstract ShortNumber ToShort(T value);
}
