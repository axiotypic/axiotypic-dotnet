// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    // F# 11 converts an array to a span or to a tensor span, and reports an error if a method accepts both. These
    // overloads keep calls that pass an array compiling. C# ignores them because the span overloads have a higher
    // priority. The parameter keeps its name for calls that give it, and a null array still counts as empty.
    /// <inheritdoc cref="MeanAsDouble{T}(ReadOnlySpan{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double MeanAsDouble<T>(this T[]? span)
        where T : struct, INumberBase<T>
    {
        return MeanAsDouble(new ReadOnlySpan<T>(span));
    }

    /// <inheritdoc cref="VarianceAsDouble{T}(ReadOnlySpan{T}, double?)"/>
    [OverloadResolutionPriority(-1)]
    public static double VarianceAsDouble<T>(this T[]? span, double? mean = null)
        where T : struct, INumberBase<T>
    {
        return VarianceAsDouble(new ReadOnlySpan<T>(span), mean);
    }

    /// <inheritdoc cref="PopulationVarianceAsDouble{T}(ReadOnlySpan{T}, double?)"/>
    [OverloadResolutionPriority(-1)]
    public static double PopulationVarianceAsDouble<T>(this T[]? span, double? mean = null)
        where T : struct, INumberBase<T>
    {
        return PopulationVarianceAsDouble(new ReadOnlySpan<T>(span), mean);
    }
}
