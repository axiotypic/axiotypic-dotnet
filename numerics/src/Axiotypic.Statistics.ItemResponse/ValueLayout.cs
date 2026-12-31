// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Says which row of a step or of a matrix of second derivatives belongs to which value.</summary>
/// <remarks>
/// In a two-parameter fit, item <c>i</c> has its slope at row <c>2i</c> and its intercept at row <c>2i + 1</c>. In a Rasch
/// fit, item <c>i</c> has its intercept at row <c>i</c>, and the shared slope comes after the last item. The two values of
/// each free curve of ability come at the end.
/// </remarks>
internal readonly record struct ValueLayout(int ItemCount, bool IsShared, int FreeCurveCount)
{
    /// <summary>The number of rows for the items, and so the first row of the curves.</summary>
    internal int ItemRows => IsShared ? ItemCount + 1 : checked(2 * ItemCount);

    internal int Count => checked(ItemRows + 2 * FreeCurveCount);

    internal int GetSlope(int item) => IsShared ? ItemCount : 2 * item;

    internal int GetIntercept(int item) => IsShared ? item : 2 * item + 1;

    /// <summary>Gets the first of the two rows of a free curve.</summary>
    internal int GetCurve(int place) => ItemRows + 2 * place;
}
