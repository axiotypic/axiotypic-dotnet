// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Turns ordered categories into the numbers that trees take.</summary>
public static class CategoryCodes
{
    /// <summary>Returns the position of each value in an ordered set of categories, or NaN for a missing value.</summary>
    /// <remarks>
    /// <para>Put the result in a column of the features, and mark it with <see cref="CategoryColumns"/>. Use one set for the
    /// training rows and for every later row. A model knows only the numbers, so another order would give a category the number of
    /// a different one.</para>
    /// <para>A value outside the set gets the number of categories in the set, one more than the last position. A model that saw no
    /// such value in training treats it as a new category.</para>
    /// </remarks>
    /// <typeparam name="T">The type of a category, such as text or an integer.</typeparam>
    /// <param name="values">The categories of the rows, such as the values of a series.</param>
    /// <param name="categories">The ordered set, such as the categories of that series.</param>
    /// <exception cref="ArgumentException">The set has no order, or its comparer is not known.</exception>
    public static double[] Encode<T>(ReadOnlySpan<T> values, IReadOnlyCategorySet<T> categories)
        where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(categories);
        if (!categories.IsOrdered)
        {
            throw new ArgumentException("The categories need an order, which gives each one its number.", nameof(categories));
        }

        var positions = new CategoryLookup<T>(categories, [.. categories]);
        var codes = new double[values.Length];
        for (var i = 0; i < codes.Length; i++)
        {
            var position = positions.IndexOf(values[i]);
            codes[i] = position >= 0 ? position
                : CategorySet.IsMissing(values[i]) ? double.NaN : positions.Keys.Count;
        }

        return codes;
    }
}
