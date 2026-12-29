// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics.Tensors;

namespace Axiotypic.Statistics;

/// <summary>
/// Computes descriptive statistics, correlations and checked sums for arrays, spans and one-dimensional tensor
/// spans.
/// </summary>
/// <remarks>
/// <para>
/// Call a member as an extension method, as in <c>values.Mean()</c>, or by name, as in <c>Stats.Mean(values)</c>. The
/// two are the same. Call the <c>Median</c> overloads that take a comparer by name. They can sort the caller's
/// values in place.
/// </para>
/// <para>
/// <c>Mean&lt;T&gt;</c> returns a <c>T</c>, so the mean of the integers 1 and 2 is 1. To keep the
/// fraction, call <see cref="MeanAsDouble{T}(ReadOnlySpan{T})"/>, or name the type of the result, as in
/// <c>values.Mean&lt;int, double&gt;()</c>.
/// </para>
/// <para>
/// Use <see cref="Sequence"/> for an <see cref="IEnumerable{T}"/> such as a filtered list, and
/// <see cref="SeriesStatistics"/> for a column from a data frame. To summarize each row or column of a matrix, use
/// <see cref="TensorStatistics"/>. For element-wise math over spans, call <see cref="TensorPrimitives"/>.
/// </para>
/// <para>
/// A missing value can be a floating-point NaN (“not a number”) or the NA marker used by number types such as
/// <c>NaInt&lt;T&gt;</c>. Check each statistic's missing-value rules before interpreting the result.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics;
///
/// int[] minutes = [2, 3, 4, 15];
/// double mean = minutes.MeanAsDouble();         // 6
/// double median = minutes.Median&lt;int, double&gt;(); // 3.5
/// </code>
/// The long wait pulls the mean up. The median depends only on the two middle waits once the values are in order.
/// </example>
[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters",
    Justification = "Overloads of a statistic share their optional parameters. The type of the values, a span or a "
        + "tensor span, and the type arguments tell a call from the other overloads.")]
public static partial class Stats
{
}
