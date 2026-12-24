// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Turns the categories of one axis into positions on the page. Get one from <see cref="PanelLayout"/>.</summary>
/// <remarks>
/// Each category has a band of the same width, and the bands fill the axis with no gap. A scale never changes, and threads can
/// share one.
/// </remarks>
public sealed class CategoryScale
{
    private readonly PreparedCategories _categories;
    private readonly PlotScale _scale;

    internal CategoryScale(PreparedCategories categories, PlotScale scale)
    {
        _categories = categories;
        _scale = scale;
        BandWidth = Math.Abs(scale.ToPosition(ExactNumber.FromInteger(1)) - scale.ToPosition(ExactNumber.FromInteger(0)));
    }

    /// <summary>Gets the room for one category, in the units of the page. A bar takes 0.8 of it.</summary>
    public double BandWidth { get; }

    /// <summary>
    /// Returns the middle of the band of a category, in the units of the page. It is a distance from the left edge for the
    /// horizontal axis and from the top edge for the vertical one.
    /// </summary>
    /// <typeparam name="T">The type of the categories. No other type is converted to it.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="category"/> is null, and the axis has no category for that.</exception>
    /// <exception cref="ArgumentException">The axis has no such category, or its categories have another type.</exception>
    public double ToPosition<T>(T category)
        where T : notnull
    {
        if (_categories is not PreparedCategories<T> categories)
        {
            throw new ArgumentException(
                $"The categories of the axis have the type {_categories.ValueType.Name}, not {typeof(T).Name}.", nameof(category));
        }

        var index = categories.IndexOf(category);
        if (index < 0)
        {
            ArgumentNullException.ThrowIfNull(category);
            throw new ArgumentException("The axis does not have this category.", nameof(category));
        }

        return _scale.ToPosition(ExactNumber.FromInteger(index));
    }
}
