// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise sine.</summary>
    /// <remarks>
    /// The memory address does not affect the result. The last bits may differ between machines. Those of one element
    /// can depend on the elements near it, and can change while a process runs, when .NET recompiles its own code.
    /// </remarks>
    public static Series<T> Sin<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TrigonometricKernels.Sin);
    }

    /// <summary>Element-wise cosine.</summary>
    /// <remarks>
    /// The memory address does not affect the result. The last bits may differ between machines. Those of one element
    /// can depend on the elements near it, and can change while a process runs, when .NET recompiles its own code.
    /// </remarks>
    public static Series<T> Cos<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TrigonometricKernels.Cos);
    }

    /// <summary>Element-wise tangent.</summary>
    /// <remarks>
    /// The result has the same bits at any memory address, on the same processor and runtime. The last bits may differ
    /// between machines, and those of one element can depend on the elements near it.
    /// </remarks>
    public static Series<T> Tan<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TrigonometricKernels.Tan);
    }

    /// <summary>Element-wise inverse sine.</summary>
    public static Series<T> Asin<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, PinnedPrimitives.Asin);
    }

    /// <summary>Element-wise inverse cosine.</summary>
    public static Series<T> Acos<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, PinnedPrimitives.Acos);
    }

    /// <summary>Element-wise inverse tangent.</summary>
    public static Series<T> Atan<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, PinnedPrimitives.Atan);
    }
}
