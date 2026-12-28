// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

internal static partial class PinnedPrimitives
{
    /// <summary>Writes the square root of x.</summary>
    public static void Sqrt<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IRootFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Sqrt(x, destination);
        }
    }

    /// <summary>Writes the cube root of x.</summary>
    public static void Cbrt<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IRootFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Cbrt(x, destination);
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

    /// <summary>Writes e raised to the power x.</summary>
    public static void Exp<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IExponentialFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Exp(x, destination);
        }
    }

    /// <summary>Writes <c>1 / (1 + exp(-x))</c>.</summary>
    public static void Sigmoid<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IExponentialFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Sigmoid(x, destination);
        }
    }

    /// <summary>Writes the natural logarithm of x.</summary>
    public static void Log<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ILogarithmicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Log(x, destination);
        }
    }

    /// <summary>Writes the base 2 logarithm of x.</summary>
    public static void Log2<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ILogarithmicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Log2(x, destination);
        }
    }

    /// <summary>Writes the base 10 logarithm of x.</summary>
    public static void Log10<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ILogarithmicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Log10(x, destination);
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

    /// <summary>Writes x, rounded to the nearest integer.</summary>
    public static void Round<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IFloatingPoint<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Round(x, destination);
        }
    }

    /// <summary>Writes x, rounded down.</summary>
    public static void Floor<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IFloatingPoint<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Floor(x, destination);
        }
    }

    /// <summary>Writes x, rounded up.</summary>
    public static void Ceiling<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IFloatingPoint<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Ceiling(x, destination);
        }
    }

    /// <summary>Writes x, rounded toward zero.</summary>
    public static void Truncate<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IFloatingPoint<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Truncate(x, destination);
        }
    }

    /// <summary>Writes the sine of x.</summary>
    public static void Sin<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Sin(x, destination);
        }
    }

    /// <summary>Writes the cosine of x.</summary>
    public static void Cos<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Cos(x, destination);
        }
    }

    /// <summary>Writes the tangent of x.</summary>
    public static void Tan<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Tan(x, destination);
        }
    }

    /// <summary>Writes the arcsine of x.</summary>
    public static void Asin<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Asin(x, destination);
        }
    }

    /// <summary>Writes the arccosine of x.</summary>
    public static void Acos<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Acos(x, destination);
        }
    }

    /// <summary>Writes the arctangent of x.</summary>
    public static void Atan<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Atan(x, destination);
        }
    }

    /// <summary>Writes the inverse hyperbolic sine of x.</summary>
    public static void Asinh<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IHyperbolicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Asinh(x, destination);
        }
    }

    /// <summary>Writes the inverse hyperbolic cosine of x.</summary>
    public static void Acosh<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IHyperbolicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Acosh(x, destination);
        }
    }

    /// <summary>Writes the inverse hyperbolic tangent of x.</summary>
    public static void Atanh<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : IHyperbolicFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.Atanh(x, destination);
        }
    }

    /// <summary>Writes x converted from degrees to radians.</summary>
    public static void DegreesToRadians<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.DegreesToRadians(x, destination);
        }
    }

    /// <summary>Writes x converted from radians to degrees.</summary>
    public static void RadiansToDegrees<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : ITrigonometricFunctions<T>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.RadiansToDegrees(x, destination);
        }
    }

    /// <summary>Writes x as the other type, and throws if it does not fit.</summary>
    public static void ConvertChecked<TFrom, TTo>(ReadOnlySpan<TFrom> x, Span<TTo> destination)
        where TFrom : INumberBase<TFrom>
        where TTo : INumberBase<TTo>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.ConvertChecked(x, destination);
        }
    }

    /// <summary>Writes x as the other type, limited to its range.</summary>
    public static void ConvertSaturating<TFrom, TTo>(ReadOnlySpan<TFrom> x, Span<TTo> destination)
        where TFrom : INumberBase<TFrom>
        where TTo : INumberBase<TTo>
    {
        fixed (byte* xPin = &Start(x), destinationPin = &Start(destination))
        {
            TensorPrimitives.ConvertSaturating(x, destination);
        }
    }
}
