// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>e^x</c>.</summary>
    /// <remarks>
    /// The result has the same bits at any memory address, on the same processor and runtime. The last bits may differ
    /// between machines.
    /// </remarks>
    public static Series<T> Exp<T>(this IReadOnlySeries<T> x)
        where T : struct, IExponentialFunctions<T>
    {
        return Map(x, ExponentialKernels.Exp);
    }
}
