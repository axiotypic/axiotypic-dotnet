// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>
    /// Sums the elements in the sequence, returning the additive identity for an empty sequence.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="sequence">The sequence of elements to use for the calculation.</param>
    /// <exception cref="OverflowException">A checked conversion or addition overflows.</exception>
    public static T SumChecked<T>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
    {
        return SumChecked<T, T>(sequence, out _);
    }

    /// <summary>
    /// Sums the elements in the sequence and returns their count.
    /// An empty sequence returns the additive identity and a count of zero.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="sequence">The sequence of elements to use for the calculation.</param>
    /// <param name="size">The number of elements in the sequence.</param>
    /// <exception cref="OverflowException">A checked conversion or addition overflows.</exception>
    public static T SumChecked<T>(IEnumerable<T> sequence, out long size)
        where T : struct, INumberBase<T>
    {
        return SumChecked<T, T>(sequence, out size);
    }

    /// <summary>
    /// Sums the elements using <typeparamref name="TResult"/> as the accumulator and result type.
    /// An empty sequence returns the additive identity.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <typeparam name="TResult">The type to use for the calculation and the result.</typeparam>
    /// <param name="sequence">The sequence of elements to use for the calculation.</param>
    public static TResult SumChecked<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        return SumChecked<T, TResult>(sequence, out _);
    }

    /// <summary>
    /// Sums the elements using <typeparamref name="TResult"/> and returns their count.
    /// An empty sequence returns the additive identity and a count of zero.
    /// </summary>
    /// <remarks>
    /// Both element conversions and additions are checked. A NaN or NA element makes the sum NaN or NA. If
    /// <typeparamref name="TResult"/> has neither, as with an integer type, it throws
    /// <see cref="OverflowException"/> with a message that says a value was missing.
    /// </remarks>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <typeparam name="TResult">The type to use for the calculation and the result.</typeparam>
    /// <param name="sequence">The sequence of elements to use for the calculation.</param>
    /// <param name="size">The number of elements in the sequence.</param>
    public static TResult SumChecked<T, TResult>(IEnumerable<T> sequence, out long size)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (sequence.TryGetSpan(out var span))
        {
            size = span.Length;
            return Stats.SumChecked<T, TResult>(span);
        }

        var result = TResult.AdditiveIdentity;
        size = 0;

        foreach (var value in sequence)
        {
            checked
            {
                size++;
                result += NumericsNumberHelper.ConvertInputChecked<T, TResult>(value);
            }
        }

        return result;
    }

    /// <summary>
    /// Sums floating-point elements using the selected compensation method.
    /// Returns NaN if any element is NaN.
    /// </summary>
    /// <param name="sequence">The sequence of elements to sum.</param>
    /// <param name="summation">The compensation method.</param>
    public static T SumChecked<T>(
        IEnumerable<T> sequence,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SumChecked<T, T>(sequence, summation);
    }

    /// <summary>
    /// Sums floating-point elements using <typeparamref name="TResult"/> and the selected compensation method.
    /// Returns NaN if any element is NaN.
    /// </summary>
    /// <param name="sequence">The sequence of elements to sum.</param>
    /// <param name="summation">The compensation method.</param>
    /// <exception cref="ArgumentOutOfRangeException">The compensation method is unknown.</exception>
    public static TResult SumChecked<T, TResult>(
        IEnumerable<T> sequence,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (sequence.TryGetSpan(out var span))
        {
            return Stats.SumChecked<T, TResult>(span, summation);
        }

        var accumulator = new FloatingPointSummation<TResult>(summation);
        foreach (var value in sequence)
        {
            accumulator.Add(TResult.CreateChecked(value));
        }
        return accumulator.GetSum();
    }
}
