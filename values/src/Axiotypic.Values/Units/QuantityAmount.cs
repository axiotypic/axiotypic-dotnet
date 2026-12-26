// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Values.Units;

internal static class QuantityAmount
{
    // Report the caller's original value even when scaling a finite amount overflows.
    public static double ToBaseUnits(double amount, double scale,
        [CallerArgumentExpression(nameof(amount))] string? paramName = null)
    {
        var converted = amount * scale;
        if (!double.IsFinite(converted))
        {
            throw new ArgumentOutOfRangeException(paramName, amount, "The amount must be finite in base units.");
        }

        return converted;
    }
}
