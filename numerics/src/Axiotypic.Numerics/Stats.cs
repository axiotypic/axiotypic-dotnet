// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Descriptive statistics and checked sums of the values in an array, a span or a rank-one tensor span: means, spread,
/// quantiles, shape and correlations. The documentation of each member states its divisor, its rule for ties and the
/// type of its result.
/// </summary>
/// <remarks>
/// <para>
/// Call a member as an extension method, as in <c>values.Mean()</c>, or by name, as in <c>Stats.Mean(values)</c>. The
/// two are the same. Only the overloads of <c>Median</c> that take a comparer are not extension methods, because they
/// sort the caller's values in place.
/// </para>
/// <para>
/// A member that has one type argument returns that type, so the mean of the integers 1 and 2 is 1. To keep the
/// fraction, call <see cref="MeanAsDouble{T}(ReadOnlySpan{T})"/>, or name the type of the result, as in
/// <c>values.Mean&lt;int, double&gt;()</c>.
/// </para>
/// <para>
/// <see cref="Sequence"/> has the reductions that need one pass over an <see cref="IEnumerable{T}"/>, and
/// <see cref="SeriesPrimitives"/> has these statistics for a series. <see cref="TensorStatistics"/> reduces one
/// dimension of a tensor. For element-wise math over spans, call <see cref="TensorPrimitives"/>.
/// </para>
/// </remarks>
[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters",
    Justification = "Overloads of a statistic share their optional parameters. The type of the values, a span or a "
        + "tensor span, and the type arguments tell a call from the other overloads.")]
public static partial class Stats
{
}
