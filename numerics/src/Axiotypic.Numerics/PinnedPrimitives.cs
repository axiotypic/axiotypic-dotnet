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
/// elements then go to its old address. The array keeps whatever those elements held before. If the memory has been
/// reused, the write can also corrupt other data. Neither gives an error. If the memory is no longer writable, the
/// process can end with an access violation.
/// </para>
/// <para>
/// .NET 11.0.1 has this fault, reported at https://github.com/dotnet/runtime/issues/138268. A pin held by the caller
/// stops the array from moving at all. The correction is in the JIT compiler, so it comes with a runtime and not with
/// the System.Numerics.Tensors package. https://github.com/axiotypic/axiotypic-dotnet/issues/1130 tracks when to call
/// TensorPrimitives again instead.
/// </para>
/// <para>
/// Each function has the signature of the one that it calls. Add another overload here when a library needs it. The
/// functions that search a span, such as <see cref="TensorPrimitives.IsFiniteAll{T}(ReadOnlySpan{T})"/>,
/// <see cref="TensorPrimitives.IndexOfMax{T}(ReadOnlySpan{T})"/> and
/// <see cref="TensorPrimitives.Max{T}(ReadOnlySpan{T})"/>, do not pin anything and do not need this.
/// </para>
/// </remarks>
internal static class PinnedPrimitives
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

    /// <summary>Writes x × y + addend, rounding the product before the sum.</summary>
    public static void MultiplyAdd<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, ReadOnlySpan<T> addend, Span<T> destination)
        where T : IAdditionOperators<T, T, T>, IMultiplyOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), addendPin = &Start(addend), destinationPin = &Start(destination))
        {
            TensorPrimitives.MultiplyAdd(x, y, addend, destination);
        }
    }

    /// <summary>Writes x × y + addend, rounding the product before the sum.</summary>
    public static void MultiplyAdd<T>(ReadOnlySpan<T> x, T y, ReadOnlySpan<T> addend, Span<T> destination)
        where T : IAdditionOperators<T, T, T>, IMultiplyOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), addendPin = &Start(addend), destinationPin = &Start(destination))
        {
            TensorPrimitives.MultiplyAdd(x, y, addend, destination);
        }
    }

    /// <summary>Writes x × y + addend, rounded once or twice, whichever is faster on this processor.</summary>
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

    /// <summary>Writes x × 2ⁿ.</summary>
    public static void ScaleB<T>(ReadOnlySpan<T> x, int n, Span<T> destination)
        where T : IFloatingPointIeee754<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.ScaleB(x, n, destination);
        }
    }

    /// <summary>Writes x raised to the power y.</summary>
    public static void Pow<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : IPowerFunctions<T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Pow(x, y, destination);
        }
    }

    /// <summary>Writes x raised to the power y.</summary>
    public static void Pow<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : IPowerFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Pow(x, y, destination);
        }
    }

    /// <summary>Writes the larger value of each pair.</summary>
    public static void Max<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Max(x, y, destination);
        }
    }

    /// <summary>Writes the larger of each value and y.</summary>
    public static void Max<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Max(x, y, destination);
        }
    }

    /// <summary>Writes the smaller value of each pair.</summary>
    public static void Min<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.Min(x, y, destination);
        }
    }

    /// <summary>Writes the smaller of each value and y.</summary>
    public static void Min<T>(ReadOnlySpan<T> x, T y, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Min(x, y, destination);
        }
    }

    /// <summary>Writes each value, limited to the range from min to max.</summary>
    public static void Clamp<T>(ReadOnlySpan<T> x, T min, T max, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Clamp(x, min, max, destination);
        }
    }

    /// <summary>Writes each value with the sign of the matching one.</summary>
    public static void CopySign<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> sign, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), signPin = &Start(sign), destinationPin = &Start(destination))
        {
            TensorPrimitives.CopySign(x, sign, destination);
        }
    }

    /// <summary>Writes each value with the sign of another.</summary>
    public static void CopySign<T>(ReadOnlySpan<T> x, T sign, Span<T> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.CopySign(x, sign, destination);
        }
    }

    /// <summary>Writes −1, 0 or 1 for the sign of each value.</summary>
    public static void Sign<T>(ReadOnlySpan<T> x, Span<int> destination)
        where T : INumber<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Sign(x, destination);
        }
    }

    /// <summary>Writes the absolute value of each value.</summary>
    public static void Abs<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : INumberBase<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Abs(x, destination);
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

    /// <summary>Writes each value, rounded down.</summary>
    public static void Floor<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IFloatingPoint<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Floor(x, destination);
        }
    }

    /// <summary>Writes each value, rounded up.</summary>
    public static void Ceiling<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IFloatingPoint<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Ceiling(x, destination);
        }
    }

    /// <summary>Writes the nearest integer to each value, and the even one if two are as near.</summary>
    public static void Round<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IFloatingPoint<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Round(x, destination);
        }
    }

    /// <summary>Writes each value, rounded toward zero.</summary>
    public static void Truncate<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IFloatingPoint<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Truncate(x, destination);
        }
    }

    /// <summary>Writes the square root of each value.</summary>
    public static void Sqrt<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IRootFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Sqrt(x, destination);
        }
    }

    /// <summary>Writes the cube root of each value.</summary>
    public static void Cbrt<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IRootFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Cbrt(x, destination);
        }
    }

    /// <summary>Writes the natural logarithm of each value.</summary>
    public static void Log<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ILogarithmicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Log(x, destination);
        }
    }

    /// <summary>Writes the base 2 logarithm of each value.</summary>
    public static void Log2<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ILogarithmicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Log2(x, destination);
        }
    }

    /// <summary>Writes the base 10 logarithm of each value.</summary>
    public static void Log10<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ILogarithmicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Log10(x, destination);
        }
    }

    /// <summary>Writes e raised to each value.</summary>
    public static void Exp<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IExponentialFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Exp(x, destination);
        }
    }

    /// <summary>Writes <c>1 / (1 + exp(-x))</c> for each value.</summary>
    public static void Sigmoid<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IExponentialFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Sigmoid(x, destination);
        }
    }

    /// <summary>Writes the sine of each value.</summary>
    public static void Sin<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Sin(x, destination);
        }
    }

    /// <summary>Writes the cosine of each value.</summary>
    public static void Cos<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Cos(x, destination);
        }
    }

    /// <summary>Writes the tangent of each value.</summary>
    public static void Tan<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Tan(x, destination);
        }
    }

    /// <summary>Writes the inverse sine of each value.</summary>
    public static void Asin<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Asin(x, destination);
        }
    }

    /// <summary>Writes the inverse cosine of each value.</summary>
    public static void Acos<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Acos(x, destination);
        }
    }

    /// <summary>Writes the inverse tangent of each value.</summary>
    public static void Atan<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Atan(x, destination);
        }
    }

    /// <summary>Writes the inverse hyperbolic sine of each value.</summary>
    public static void Asinh<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IHyperbolicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Asinh(x, destination);
        }
    }

    /// <summary>Writes the inverse hyperbolic cosine of each value.</summary>
    public static void Acosh<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IHyperbolicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Acosh(x, destination);
        }
    }

    /// <summary>Writes the inverse hyperbolic tangent of each value.</summary>
    public static void Atanh<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IHyperbolicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Atanh(x, destination);
        }
    }

    /// <summary>Converts each value from degrees to radians.</summary>
    public static void DegreesToRadians<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.DegreesToRadians(x, destination);
        }
    }

    /// <summary>Converts each value from radians to degrees.</summary>
    public static void RadiansToDegrees<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.RadiansToDegrees(x, destination);
        }
    }

    /// <summary>Converts each value, and throws if the other type cannot hold it.</summary>
    public static void ConvertChecked<TFrom, TTo>(ReadOnlySpan<TFrom> source, Span<TTo> destination)
        where TFrom : INumberBase<TFrom>
        where TTo : INumberBase<TTo>
    {
        fixed (byte* sourcePin = &Start(source), destinationPin = &Start(destination))
        {
            TensorPrimitives.ConvertChecked(source, destination);
        }
    }

    /// <summary>Converts each value, and gives the nearest limit if the other type cannot hold it.</summary>
    public static void ConvertSaturating<TFrom, TTo>(ReadOnlySpan<TFrom> source, Span<TTo> destination)
        where TFrom : INumberBase<TFrom>
        where TTo : INumberBase<TTo>
    {
        fixed (byte* sourcePin = &Start(source), destinationPin = &Start(destination))
        {
            TensorPrimitives.ConvertSaturating(source, destination);
        }
    }

    /// <summary>Writes x | y, for the bits of the values.</summary>
    public static void BitwiseOr<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination)
        where T : IBitwiseOperators<T, T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y), destinationPin = &Start(destination))
        {
            TensorPrimitives.BitwiseOr(x, y, destination);
        }
    }

    /// <summary>Returns the sum of the products of each pair.</summary>
    public static T Dot<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>, IMultiplyOperators<T, T, T>, IMultiplicativeIdentity<T, T>
    {
        fixed (byte* xPin = &Start(x), yPin = &Start(y))
        {
            return TensorPrimitives.Dot(x, y);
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

    // A byte pointer to this only pins the span. Nothing reads or writes through it, so any element type will do.
    private static ref byte Start<T>(ReadOnlySpan<T> values)
    {
        // SAFETY: the reference has the lifetime of the span, and the callers never read or write through it.
        unsafe
        {
            return ref Unsafe.As<T, byte>(ref MemoryMarshal.GetReference(values));
        }
    }
}
