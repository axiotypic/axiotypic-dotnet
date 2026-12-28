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
internal static partial class PinnedPrimitives
{
    /// <summary>Writes x + y.</summary>
    public static void Add<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Add(x, y, destination);
        }
    }

    /// <summary>Writes x + y.</summary>
    public static void Add<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Add(x, y, destination);
        }
    }

    /// <summary>Writes x − y.</summary>
    public static void Subtract<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : ISubtractionOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Subtract(x, y, destination);
        }
    }

    /// <summary>Writes x − y.</summary>
    public static void Subtract<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : ISubtractionOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Subtract(x, y, destination);
        }
    }

    /// <summary>Writes x − y.</summary>
    public static void Subtract<T>(T x, ReadOnlySpan<T> y, Span<T> destination)
        where T : ISubtractionOperators<T, T, T>
    {
        fixed (byte* yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Subtract(x, y, destination);
        }
    }

    /// <summary>Writes x × y.</summary>
    public static void Multiply<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : IMultiplyOperators<T, T, T>, IMultiplicativeIdentity<T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Multiply(x, y, destination);
        }
    }

    /// <summary>Writes x × y.</summary>
    public static void Multiply<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : IMultiplyOperators<T, T, T>, IMultiplicativeIdentity<T, T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Multiply(x, y, destination);
        }
    }

    /// <summary>Writes x ÷ y.</summary>
    public static void Divide<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : IDivisionOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Divide(x, y, destination);
        }
    }

    /// <summary>Writes x ÷ y.</summary>
    public static void Divide<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : IDivisionOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Divide(x, y, destination);
        }
    }

    /// <summary>Writes x ÷ y.</summary>
    public static void Divide<T>(T x, ReadOnlySpan<T> y, Span<T> destination)
        where T : IDivisionOperators<T, T, T>
    {
        fixed (byte* yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Divide(x, y, destination);
        }
    }

    /// <summary>Writes −x.</summary>
    public static void Negate<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IUnaryNegationOperators<T, T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Negate(x, destination);
        }
    }

    /// <summary>Writes the absolute value of x.</summary>
    public static void Abs<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : INumberBase<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Abs(x, destination);
        }
    }

    /// <summary>Writes −1, 0 or 1 for the sign of x.</summary>
    public static void Sign<T>(ReadOnlySpan<T> x, Span<int> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Sign(x, destination);
        }
    }

    /// <summary>Writes x with the sign of the other value.</summary>
    public static void CopySign<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> sign, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), signPin = &Start(sign), destinationPin = &Start(destination))
        {
            TensorPrimitives.CopySign(x, sign, destination);
        }
    }

    /// <summary>Writes x with the sign of the other value.</summary>
    public static void CopySign<T>(ReadOnlySpan<T> x, T sign, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.CopySign(x, sign, destination);
        }
    }

    /// <summary>Writes the larger of x and y.</summary>
    public static void Max<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Max(x, y, destination);
        }
    }

    /// <summary>Writes the larger of x and y.</summary>
    public static void Max<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Max(x, y, destination);
        }
    }

    /// <summary>Writes the smaller of x and y.</summary>
    public static void Min<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Min(x, y, destination);
        }
    }

    /// <summary>Writes the smaller of x and y.</summary>
    public static void Min<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Min(x, y, destination);
        }
    }

    /// <summary>Writes x, limited to the range from min to max.</summary>
    public static void Clamp<T>(ReadOnlySpan<T> x, T min, T max, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Clamp(x, min, max, destination);
        }
    }

    /// <summary>Writes x × y + addend, and rounds the product before the sum.</summary>
    public static void MultiplyAdd<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, ReadOnlySpan<T> addend, Span<T> destination)
        where T : IAdditionOperators<T, T, T>, IMultiplyOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), addendPin = &Start(addend),
            destinationPin = &Start(destination))
        {
            TensorPrimitives.MultiplyAdd(x, y, addend, destination);
        }
    }

    /// <summary>Writes x × y + addend, and rounds the product before the sum.</summary>
    public static void MultiplyAdd<T>(ReadOnlySpan<T> x, T y, ReadOnlySpan<T> addend, Span<T> destination)
        where T : IAdditionOperators<T, T, T>, IMultiplyOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), addendPin = &Start(addend), destinationPin = &Start(destination))
        {
            TensorPrimitives.MultiplyAdd(x, y, addend, destination);
        }
    }

    /// <summary>Writes x × y + addend, rounded once or twice, whichever is faster.</summary>
    public static void MultiplyAddEstimate<T>(ReadOnlySpan<T> x, T y, ReadOnlySpan<T> addend, Span<T> destination)
        where T : INumberBase<T>
    {
        fixed (byte* xPin = &Start(x), addendPin = &Start(addend), destinationPin = &Start(destination))
        {
            TensorPrimitives.MultiplyAddEstimate(x, y, addend, destination);
        }
    }

    /// <summary>Writes x × y + addend, rounded once.</summary>
    public static void FusedMultiplyAdd<T>(ReadOnlySpan<T> x, T y, ReadOnlySpan<T> addend, Span<T> destination)
        where T : IFloatingPointIeee754<T>
    {
        fixed (byte* xPin = &Start(x), addendPin = &Start(addend), destinationPin = &Start(destination))
        {
            TensorPrimitives.FusedMultiplyAdd(x, y, addend, destination);
        }
    }

    /// <summary>Returns the sum of the products of each pair.</summary>
    public static T Dot<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>, IMultiplyOperators<T, T, T>,
            IMultiplicativeIdentity<T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y))
        {
            return TensorPrimitives.Dot(x, y);
        }
    }

    /// <summary>Returns the sum of the values.</summary>
    public static T Sum<T>(ReadOnlySpan<T> x)
        where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>
    {
        fixed (byte* xPin = &Start(x))
        {
            return TensorPrimitives.Sum(x);
        }
    }

    /// <summary>Returns the sum of the absolute values.</summary>
    public static T SumOfMagnitudes<T>(ReadOnlySpan<T> x)
        where T : INumberBase<T>
    {
        fixed (byte* xPin = &Start(x))
        {
            return TensorPrimitives.SumOfMagnitudes(x);
        }
    }

    /// <summary>Returns the sum of the squares.</summary>
    public static T SumOfSquares<T>(ReadOnlySpan<T> x)
        where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>, IMultiplyOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x))
        {
            return TensorPrimitives.SumOfSquares(x);
        }
    }

    /// <summary>Returns the square root of the sum of the squares.</summary>
    public static T Norm<T>(ReadOnlySpan<T> x)
        where T : IRootFunctions<T>
    {
        fixed (byte* xPin = &Start(x))
        {
            return TensorPrimitives.Norm(x);
        }
    }

    // T can be any type here, so a caller pins the first byte. That pins the whole array. An empty span may give a null
    // reference, which pins nothing.
    private static ref byte Start<T>(ReadOnlySpan<T> span)
    {
        // SAFETY: the callers only pin the byte. Nothing reads or writes it.
        unsafe
        {
            return ref Unsafe.As<T, byte>(ref MemoryMarshal.GetReference(span));
        }
    }
}
