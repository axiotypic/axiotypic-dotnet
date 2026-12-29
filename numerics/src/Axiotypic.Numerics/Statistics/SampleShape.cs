// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>Describes how the values of a sample are spread, for a figure or a summary.</summary>
/// <remarks>
/// Calculations use double precision. For the median absolute deviation and interquartile range, subtracting a common
/// origin first can preserve differences between large integers or decimals. Otherwise close values can round to the
/// same number. For the share of values at or below each point, use <see cref="EmpiricalDistribution"/>.
/// </remarks>
public static partial class SampleShape
{
}
