// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Maps named categories to numeric codes for use in a feature matrix.</summary>
public static class CategoryCodes
{
    /// <summary>Encodes each value by its zero-based position in an ordered category set.</summary>
    /// <typeparam name="T">The type of the category keys, for example strings.</typeparam>
    /// <param name="values">One value per row, in row order. A null reference is missing.</param>
    /// <param name="categories">The ordered set that assigns a stable code to each known key.</param>
    /// <returns>A new array with one code per value. Missing values give NaN. All other values outside
    /// the set share one code equal to the size of the set.</returns>
    /// <remarks>
    /// Mark the resulting feature with <see cref="CategoryColumns"/>. Reuse the same mapping for training
    /// and prediction. The model sees only the numbers. Changing the order later can silently change their meaning.
    /// <para>For keys A and B, the values B, C and D give codes 1, 2 and 2. If training included C, the
    /// model already knows code 2. It cannot tell D from C or flag D as a new code.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="categories"/> is null.</exception>
    /// <exception cref="ArgumentException">The set has no order or its comparer is unknown.</exception>
    public static double[] Encode<T>(ReadOnlySpan<T?> values, IReadOnlyCategorySet<T> categories)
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
            if (values[i] is not { } value || CategorySet.IsMissing(value))
            {
                codes[i] = double.NaN;
                continue;
            }

            var position = positions.IndexOf(value);
            codes[i] = position >= 0 ? position : positions.Keys.Count;
        }

        return codes;
    }
}
