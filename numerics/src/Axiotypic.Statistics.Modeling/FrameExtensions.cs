// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Resolves typed model inputs without choosing an arbitrary duplicate name.</summary>
public static class FrameExtensions
{
    /// <summary>Finds one ordinal name match before checking its type.</summary>
    /// <remarks>Uses the same validation as the Numerics <c>Column&lt;T&gt;(name)</c> extension.</remarks>
    /// <exception cref="ArgumentNullException">The frame or name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank, missing or ambiguous, the type is wrong or unsupported, or the frame has unequal lengths.</exception>
    public static IReadOnlySeries<T> RequireUniqueSeries<T>(this IReadOnlyDataFrame frame, string name)
        where T : IEquatable<T> => frame.Column<T>(name);

    internal static IReadOnlySeries<T> RequireType<T>(this IReadOnlySeries series, string name, string parameter)
        where T : IEquatable<T> =>
        series as IReadOnlySeries<T> ?? throw WrongType(name, typeof(T), parameter);

    /// <summary>Checks a series against its use before anything reads its values.</summary>
    /// <remarks>A caller can write a series that reports a type or a length that its values do not have.</remarks>
    /// <param name="series">A series that a <see cref="FrameColumnIndex"/> accepted.</param>
    /// <param name="name">The name of the column, for an error.</param>
    /// <param name="itemType">The exact type that the values need.</param>
    /// <param name="parameter">The caller's parameter.</param>
    /// <exception cref="ArgumentException">The type or the number of values is wrong.</exception>
    internal static void CheckValues(this IReadOnlySeries series, string name, Type itemType, string parameter)
    {
        var operations = series.ItemType == itemType ? Series.OperationsFor(series) : null;
        if (operations?.Accepts(series) != true)
        {
            throw WrongType(name, itemType, parameter);
        }

        operations.CheckLength(series, parameter);
    }

    private static ArgumentException WrongType(string name, Type itemType, string parameter) =>
        new($"Input '{MessageText.Describe(name)}' requires {itemType.Name} values.", parameter);

    internal static ArgumentException Ambiguous(string name, string parameter) =>
        new($"Ambiguous input '{MessageText.Describe(name)}'.", parameter);

    internal static ArgumentException Missing(string name, string parameter) =>
        new($"Missing input '{MessageText.Describe(name)}'.", parameter);
}
