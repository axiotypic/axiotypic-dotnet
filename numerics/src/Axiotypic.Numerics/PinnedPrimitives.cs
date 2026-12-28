// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// <see cref="TensorPrimitives"/> calls that keep their data pinned until they return, so that a garbage collection
/// cannot make them give a wrong result.
/// </summary>
/// <remarks>
/// <para>
/// For more than eight hardware vectors, TensorPrimitives pins the spans, and then calculates the last few elements
/// after it has released them. On Arm64 the compiled code releases the destination one instruction before it tells the
/// garbage collector about the pointer that it still uses. A collection at that point can move the array, and the last
/// elements then go to its old address. The array keeps whatever those elements held before. The caller sees no error.
/// </para>
/// <para>
/// .NET 11.0.1 has this fault, reported at https://github.com/dotnet/runtime/issues/138268. A pin held by the caller
/// stops the array from moving at all. Once all supported runtimes have a correction, call TensorPrimitives instead.
/// </para>
/// <para>
/// The functions that search a span, such as <see cref="TensorPrimitives.IsFiniteAll{T}(ReadOnlySpan{T})"/>,
/// <see cref="TensorPrimitives.IndexOfMax{T}(ReadOnlySpan{T})"/> and
/// <see cref="TensorPrimitives.Max{T}(ReadOnlySpan{T})"/>, do not pin anything and do not need this.
/// </para>
/// </remarks>
internal static class PinnedPrimitives
{
    /// <summary>Writes x + y.</summary>
    public static void Add(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        fixed (double* xPin = x, yPin = y, destinationPin = destination)
        {
            TensorPrimitives.Add(x, y, destination);
        }
    }

    /// <summary>Writes x + y.</summary>
    public static void Add(ReadOnlySpan<double> x, double y, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.Add(x, y, destination);
        }
    }

    /// <summary>Writes x − y.</summary>
    public static void Subtract(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        fixed (double* xPin = x, yPin = y, destinationPin = destination)
        {
            TensorPrimitives.Subtract(x, y, destination);
        }
    }

    /// <summary>Writes x − y.</summary>
    public static void Subtract(ReadOnlySpan<double> x, double y, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.Subtract(x, y, destination);
        }
    }

    /// <summary>Writes x − y.</summary>
    public static void Subtract(double x, ReadOnlySpan<double> y, Span<double> destination)
    {
        fixed (double* yPin = y, destinationPin = destination)
        {
            TensorPrimitives.Subtract(x, y, destination);
        }
    }

    /// <summary>Writes x × y.</summary>
    public static void Multiply(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        fixed (double* xPin = x, yPin = y, destinationPin = destination)
        {
            TensorPrimitives.Multiply(x, y, destination);
        }
    }

    /// <summary>Writes x × y.</summary>
    public static void Multiply(ReadOnlySpan<double> x, double y, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.Multiply(x, y, destination);
        }
    }

    /// <summary>Writes x ÷ y.</summary>
    public static void Divide(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        fixed (double* xPin = x, yPin = y, destinationPin = destination)
        {
            TensorPrimitives.Divide(x, y, destination);
        }
    }

    /// <summary>Writes x ÷ y.</summary>
    public static void Divide(ReadOnlySpan<double> x, double y, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.Divide(x, y, destination);
        }
    }

    /// <summary>Writes x ÷ y.</summary>
    public static void Divide(double x, ReadOnlySpan<double> y, Span<double> destination)
    {
        fixed (double* yPin = y, destinationPin = destination)
        {
            TensorPrimitives.Divide(x, y, destination);
        }
    }

    /// <summary>Writes x × y + addend, rounding the product before the sum.</summary>
    public static void MultiplyAdd(ReadOnlySpan<double> x, ReadOnlySpan<double> y, ReadOnlySpan<double> addend, Span<double> destination)
    {
        fixed (double* xPin = x, yPin = y, addendPin = addend, destinationPin = destination)
        {
            TensorPrimitives.MultiplyAdd(x, y, addend, destination);
        }
    }

    /// <summary>Writes x × y + addend, rounding the product before the sum.</summary>
    public static void MultiplyAdd(ReadOnlySpan<double> x, double y, ReadOnlySpan<double> addend, Span<double> destination)
    {
        fixed (double* xPin = x, addendPin = addend, destinationPin = destination)
        {
            TensorPrimitives.MultiplyAdd(x, y, addend, destination);
        }
    }

    /// <summary>Writes x × y + addend, rounded once.</summary>
    public static void FusedMultiplyAdd(ReadOnlySpan<double> x, double y, ReadOnlySpan<double> addend, Span<double> destination)
    {
        fixed (double* xPin = x, addendPin = addend, destinationPin = destination)
        {
            TensorPrimitives.FusedMultiplyAdd(x, y, addend, destination);
        }
    }

    /// <summary>Writes the larger value of each pair.</summary>
    public static void Max(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        fixed (double* xPin = x, yPin = y, destinationPin = destination)
        {
            TensorPrimitives.Max(x, y, destination);
        }
    }

    /// <summary>Writes the smaller of each value and y.</summary>
    public static void Min(ReadOnlySpan<double> x, double y, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.Min(x, y, destination);
        }
    }

    /// <summary>Writes each value with the sign of another.</summary>
    public static void CopySign(ReadOnlySpan<double> x, double sign, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.CopySign(x, sign, destination);
        }
    }

    /// <summary>Writes −x.</summary>
    public static void Negate(ReadOnlySpan<double> x, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.Negate(x, destination);
        }
    }

    /// <summary>Writes the square root of each value.</summary>
    public static void Sqrt(ReadOnlySpan<double> x, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.Sqrt(x, destination);
        }
    }

    /// <summary>Writes the natural logarithm of each value.</summary>
    public static void Log(ReadOnlySpan<double> x, Span<double> destination)
    {
        fixed (double* xPin = x, destinationPin = destination)
        {
            TensorPrimitives.Log(x, destination);
        }
    }

    /// <summary>Writes e raised to each value.</summary>
    public static void Exp<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : struct, IExponentialFunctions<T>
    {
        // SAFETY: the byte pointers only pin the spans. Nothing reads or writes through them.
        unsafe
        {
            fixed (byte* xPin = &Unsafe.As<T, byte>(ref MemoryMarshal.GetReference(x)),
                destinationPin = &Unsafe.As<T, byte>(ref MemoryMarshal.GetReference(destination)))
            {
                TensorPrimitives.Exp(x, destination);
            }
        }
    }

    /// <summary>Writes <c>1 / (1 + exp(-x))</c> for each value.</summary>
    public static void Sigmoid<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : struct, IExponentialFunctions<T>
    {
        // SAFETY: the byte pointers only pin the spans. Nothing reads or writes through them.
        unsafe
        {
            fixed (byte* xPin = &Unsafe.As<T, byte>(ref MemoryMarshal.GetReference(x)),
                destinationPin = &Unsafe.As<T, byte>(ref MemoryMarshal.GetReference(destination)))
            {
                TensorPrimitives.Sigmoid(x, destination);
            }
        }
    }

    /// <summary>Returns the sum of the products of each pair.</summary>
    public static double Dot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        fixed (double* xPin = x, yPin = y)
        {
            return TensorPrimitives.Dot(x, y);
        }
    }

    /// <summary>Returns the sum of the values.</summary>
    public static double Sum(ReadOnlySpan<double> x)
    {
        fixed (double* xPin = x)
        {
            return TensorPrimitives.Sum(x);
        }
    }

    /// <summary>Returns the sum of the absolute values.</summary>
    public static double SumOfMagnitudes(ReadOnlySpan<double> x)
    {
        fixed (double* xPin = x)
        {
            return TensorPrimitives.SumOfMagnitudes(x);
        }
    }

    /// <summary>Returns the sum of the squares.</summary>
    public static double SumOfSquares(ReadOnlySpan<double> x)
    {
        fixed (double* xPin = x)
        {
            return TensorPrimitives.SumOfSquares(x);
        }
    }
}
