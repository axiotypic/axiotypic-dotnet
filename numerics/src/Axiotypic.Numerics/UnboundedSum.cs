// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Adds values from left to right, scaled down so that no number of finite values can overflow on the way. The total is
/// infinite only if the sum does not fit in a double, and then it has the sign of the sum. One infinite value keeps its
/// sign too. Values far smaller than the largest double can lose digits, so use this only when an ordinary sum fails.
/// </summary>
internal struct UnboundedSum
{
    // No sum has 2^64 values.
    private const double Scale = 18446744073709551616.0;

    private double _scaled;

    public void Add(double value) => _scaled += value * (1.0 / Scale);

    public readonly double Total => _scaled * Scale;
}
