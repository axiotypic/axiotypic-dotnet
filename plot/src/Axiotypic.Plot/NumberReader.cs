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
        AddFloat<Half>();
        AddFloat<BFloat16>();
        AddFloat<float>();
        AddFloat<double>();
        AddFloat<NFloat>();
        return readers;

        void AddInteger<T>()
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            var reader = new IntegerReader<T>();
            readers.Add(typeof(T), reader);
            readers.Add(typeof(NaInt<T>), new NaReader<NaInt<T>, T>(reader));
        }

        void AddFloat<T>()
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            var reader = new FloatReader<T>();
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
    }

    private sealed class FloatReader<T> : NumberReader<T>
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
}
