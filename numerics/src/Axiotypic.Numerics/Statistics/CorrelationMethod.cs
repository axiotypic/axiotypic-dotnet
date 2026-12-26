// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>The kind of correlation between two columns.</summary>
public enum CorrelationMethod
{
    /// <summary>
    /// How close the pairs lie to a straight line, as
    /// <see cref="SpanPrimitives.PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/> gives.
    /// </summary>
    Pearson,

    /// <summary>
    /// How consistently one column rises with the other, as
    /// <see cref="SpanPrimitives.SpearmanCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/> gives.
    /// </summary>
    Spearman,
}
