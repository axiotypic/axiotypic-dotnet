// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Runs a reduction whose result can represent missing values and whose arithmetic cannot throw
/// on a present input. Checked integer and decimal reductions must observe faults in input order.
/// </summary>
internal static class FloatingReduction
{
    internal interface IOperation<TResult>
    {
        TResult Missing { get; }

        TResult Invoke<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T>;
    }

    // Dispatch here so generic callers (including series and sequences) get the same fast path.
    // The type tests fold away for a concrete value type. Keep the original precision for the
    // variance kernels, which may need to subtract two large integers before converting to double.
    internal static TResult Apply<T, TResult, TOperation>(ReadOnlySpan<T> span, TOperation operation)
        where T : struct, INumberBase<T>
        where TOperation : struct, IOperation<TResult>
    {
        if (typeof(T) == typeof(NaInt<int>)) return Integer<int>(span, operation);
        if (typeof(T) == typeof(NaInt<long>)) return Integer<long>(span, operation);
        if (typeof(T) == typeof(NaInt<short>)) return Integer<short>(span, operation);
        if (typeof(T) == typeof(NaInt<sbyte>)) return Integer<sbyte>(span, operation);
        if (typeof(T) == typeof(NaInt<uint>)) return Integer<uint>(span, operation);
        if (typeof(T) == typeof(NaInt<ulong>)) return Integer<ulong>(span, operation);
        if (typeof(T) == typeof(NaInt<ushort>)) return Integer<ushort>(span, operation);
        if (typeof(T) == typeof(NaInt<byte>)) return Integer<byte>(span, operation);
        if (typeof(T) == typeof(NaInt<Int128>)) return Integer<Int128>(span, operation);
        if (typeof(T) == typeof(NaInt<UInt128>)) return Integer<UInt128>(span, operation);
        if (typeof(T) == typeof(NaInt<nint>)) return Integer<nint>(span, operation);
        if (typeof(T) == typeof(NaInt<nuint>)) return Integer<nuint>(span, operation);
        if (typeof(T) == typeof(NaInt<DateTime64>)) return Integer<DateTime64>(span, operation);

        // IEEE arithmetic already propagates the underlying NaN. Avoid a second pass.
        if (typeof(T) == typeof(NaFloat<double>)) return operation.Invoke(AsValues<double>(span));
        if (typeof(T) == typeof(NaFloat<float>)) return operation.Invoke(AsValues<float>(span));
        if (typeof(T) == typeof(NaFloat<Half>)) return operation.Invoke(AsValues<Half>(span));

        return operation.Invoke(span);

        static TResult Integer<TValue>(ReadOnlySpan<T> source, TOperation op)
            where TValue : struct, IBinaryInteger<TValue>, IMinMaxValue<TValue>
        {
            var values = AsValues<TValue>(source);
            return values.Contains(NaInt<TValue>.Sentinel) ? op.Missing : op.Invoke(values);
        }

        static ReadOnlySpan<TValue> AsValues<TValue>(ReadOnlySpan<T> source) where TValue : struct
        {
            // SAFETY: The type checks above pair each sequential, single-field NA wrapper
            // with its exact field type. The read-only view keeps the original bounds and lifetime.
            unsafe
            {
                return MemoryMarshal.Cast<T, TValue>(source);
            }
        }
    }

    /// <summary>Views a span of <see cref="double"/> values, typed by a generic caller, as doubles.</summary>
    internal static ReadOnlySpan<double> AsDoubles<T>(ReadOnlySpan<T> values) where T : struct
    {
        Debug.Assert(typeof(T) == typeof(double));

        // SAFETY: The caller has checked that T is double, so the view has the same elements,
        // bounds and lifetime.
        unsafe
        {
            return MemoryMarshal.Cast<T, double>(values);
        }
    }
}
