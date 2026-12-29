// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One observed count, either known exactly or reported between two inclusive limits.</summary>
/// <remarks>Equal limits mean an exact count. The default value means an exact zero.</remarks>
public readonly record struct CountRange
{
    /// <summary>Records a known count.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
    public CountRange(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Lower = Upper = count;
    }

    /// <summary>Records a count from <paramref name="lower"/> through <paramref name="upper"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The lower limit is negative or the upper limit is smaller.</exception>
    public CountRange(int lower, int upper)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lower);
        ArgumentOutOfRangeException.ThrowIfLessThan(upper, lower);
        Lower = lower;
        Upper = upper;
    }

    /// <summary>Gets the smallest possible count.</summary>
    public int Lower { get; }

    /// <summary>Gets the largest possible count.</summary>
    public int Upper { get; }

    /// <summary>Returns whether a value, such as a simulated count, is an integer in the range.</summary>
    public bool Contains(double count) => count >= Lower && count <= Upper && double.IsInteger(count);
}
