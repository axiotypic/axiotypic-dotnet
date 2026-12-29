// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>
/// How to choose the median when the input has an even number of elements.
/// (When the count is odd, the single middle element is always the median
/// regardless of this setting.)
/// </summary>
/// <remarks>
/// For a median with a comparer, the smaller element is the one that comes first in the order of the comparer.
/// </remarks>
public enum MedianMethod
{
    /// <summary>Return the arithmetic mean of the two middle elements.</summary>
    MeanOfMiddleTwo,

    /// <summary>Return the smaller of the two middle elements (the lower median).</summary>
    SmallerOfMiddleTwo,

    /// <summary>Return the larger of the two middle elements (the upper median).</summary>
    LargerOfMiddleTwo
}
