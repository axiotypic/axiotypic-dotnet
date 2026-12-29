// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Treats values as equal when the default comparer does and they also agree in the detail that it ignores: the offset
/// of a <see cref="DateTimeOffset"/>, the kind of a <see cref="DateTime"/>, the sign of a zero, the bits of a NaN and
/// the scale of a <see cref="decimal"/>.
/// </summary>
/// <remarks>
/// No comparer that reads the value of a series element can tell apart two that are equal here. One that compares
/// references can still tell apart two strings with the same text.
/// </remarks>
internal sealed class ExactEqualityComparer<T> : IEqualityComparer<T>
    where T : IEquatable<T>
{
    private ExactEqualityComparer()
    {
    }

    /// <summary>
    /// Gets the comparer. If default equality ignores nothing in <typeparamref name="T"/>, this is
    /// <see cref="SeededEqualityComparer{T}.Instance"/>, which is <see langword="null"/> for text.
    /// </summary>
    public static IEqualityComparer<T>? Instance { get; } =
        typeof(T) == typeof(double) || typeof(T) == typeof(NaFloat<double>)
        || typeof(T) == typeof(float) || typeof(T) == typeof(NaFloat<float>)
        || typeof(T) == typeof(Half) || typeof(T) == typeof(NaFloat<Half>)
        || typeof(T) == typeof(decimal) || typeof(T) == typeof(NaValue<decimal>)
        || typeof(T) == typeof(DateTime) || typeof(T) == typeof(NaValue<DateTime>)
        || typeof(T) == typeof(DateTimeOffset) || typeof(T) == typeof(NaValue<DateTimeOffset>)
            ? new ExactEqualityComparer<T>()
            : SeededEqualityComparer<T>.Instance;

    public bool Equals(T? x, T? y)
    {
        return EqualityComparer<T>.Default.Equals(x, y) && (x is null || y is null || GetDetail(x) == GetDetail(y));
    }

    public int GetHashCode(T value)
    {
        // HashCode takes the 32-bit hash of each argument, and many numbers share that hash whatever its seed is.
        var hash = (uint)SeededEqualityComparer<T>.Instance!.GetHashCode(value);
        return SeededHash.Compute(new UInt128((ulong)GetDetail(value), hash));
    }

    // Values that are equal by default and have the same detail are the same value.
    private static long GetDetail(T value)
    {
        return value switch
        {
            double number => BitConverter.DoubleToInt64Bits(number),
            float number => BitConverter.SingleToInt32Bits(number),
            Half number => BitConverter.HalfToInt16Bits(number),
            NaFloat<double> number => BitConverter.DoubleToInt64Bits(number),
            NaFloat<float> number => BitConverter.SingleToInt32Bits(number),
            NaFloat<Half> number => BitConverter.HalfToInt16Bits(number),
            decimal number => GetDetail(number),
            NaValue<decimal> { HasValue: true } number => GetDetail(number.Value),
            DateTime date => GetDetail(date),
            NaValue<DateTime> { HasValue: true } date => GetDetail(date.Value),
            DateTimeOffset date => date.Offset.Ticks,
            NaValue<DateTimeOffset> { HasValue: true } date => date.Value.Offset.Ticks,
            _ => 0,
        };
    }

    // Equal decimals can differ in scale, and zero can have either sign.
    private static long GetDetail(decimal number)
    {
        return decimal.IsNegative(number) ? ~number.Scale : number.Scale;
    }

    // Kind does not tell apart the two passes of an hour that the local clock repeats, but the binary form does.
    private static long GetDetail(DateTime date)
    {
        return date.ToBinary();
    }
}
