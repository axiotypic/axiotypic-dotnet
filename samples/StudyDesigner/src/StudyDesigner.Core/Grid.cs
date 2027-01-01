// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>The positions where a curve is calculated.</summary>
internal static class Grid
{
    /// <summary>Evenly spaced values that include both ends.</summary>
    public static IEnumerable<double> Between(double first, double last, int count) =>
        Enumerable.Range(0, count).Select(i => i == count - 1 ? last : first + ((last - first) * i / (count - 1)));

    /// <summary>Whole sizes. They are closer together at small sizes, where a curve bends most.</summary>
    public static IEnumerable<int> Sizes(int smallest, int largest, int count) => Between(0, 1, count)
        .Select(share => smallest + (int)double.Round((largest - smallest) * double.Pow(share, 1.7)))
        .Distinct();
}
