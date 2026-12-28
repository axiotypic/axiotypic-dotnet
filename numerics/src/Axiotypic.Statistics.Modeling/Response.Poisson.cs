// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

public closed partial class Response
{
    /// <summary>Copies non-negative counts, one per observation.</summary>
    public static PoissonResponse Poisson(ReadOnlySpan<int> counts) => Poisson<int>(counts);

    /// <summary>Copies integral counts and retains their missing coordinates.</summary>
    public static PoissonResponse Poisson<T>(ReadOnlySpan<T> counts) where T : struct, INumberBase<T>
        => new(Counts.Read("counts", counts));

    /// <summary>Snapshots a numeric series of counts.</summary>
    public static PoissonResponse Poisson<T>(IReadOnlySeries<T> counts) where T : struct, INumberBase<T>
        => new(Counts.Read("counts", counts));
}
