// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Drawing;

/// <summary>Keeps infinities and NaN out of every geometry value.</summary>
internal static class Finite
{
    /// <summary>Returns a finite argument, or throws an exception that names it.</summary>
    internal static double Argument(double value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        return double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "Use a finite number.");
    }

    /// <summary>Returns a finite argument that is zero or more. Negative zero is zero.</summary>
    internal static double Length(double value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        return Argument(value, name) >= 0
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "Use a length of zero or more.");
    }

    /// <summary>Returns a finite result. Finite inputs can only fail this by being too large.</summary>
    internal static double Result(double value)
    {
        return double.IsFinite(value) ? value : throw new OverflowException("The result is too large for a coordinate.");
    }
}
