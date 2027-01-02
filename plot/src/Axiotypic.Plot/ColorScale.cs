// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>Says how a panel turns numbers into the colors of its points and cells. A scale never changes, and threads can share one.</summary>
/// <remarks>
/// <para>
/// Give a layer its numbers with <see cref="Layer.WithColorValues{T}(Column{T})"/>, and the panel a scale with
/// <see cref="Panel.WithColorScale"/>. A heat map brings its own numbers. A panel without a scale of its own uses
/// <see cref="LowToHigh()"/>. Each such panel has a color bar on its right. The theme of the figure chooses the colors.
/// </para>
/// <para>
/// Without fixed limits, the scale runs from the smallest to the largest number of the points that have a position. The limits of
/// the two axes do not change it. If all numbers are equal, they get the color halfway along the scale, and the limits
/// lie at equal distances on either side.
/// </para>
/// <para>
/// A number outside fixed limits gets the color of the nearer limit, and the bar then ends in a point on that side. A point whose
/// number is missing has no fill, and such a cell of a heat map has diagonal lines. The bar then has a key for it.
/// </para>
/// <para>Two scales are equal when they have the same middle, typed limits, title and label for missing values.</para>
/// </remarks>
public sealed class ColorScale
{
    /// <summary>What a reader sees beside the sample of a missing value if the caller chooses no other text.</summary>
    internal const string DefaultMissingLabel = "Missing";

    private static readonly ColorScale _lowToHigh = new(null, null, null, null);

    private ColorScale(ColorMiddle? middle, Domain? domain, string? title, string? missingLabel)
    {
        Middle = middle;
        Domain = domain;
        Title = title;
        MissingLabel = missingLabel;
    }

    /// <summary>Gets the value with the neutral color, or null for a scale from low to high.</summary>
    internal ColorMiddle? Middle { get; }

    /// <summary>Gets the limits, or null when they come from the data.</summary>
    internal Domain? Domain { get; }

    internal string? Title { get; }

    internal string? MissingLabel { get; }

    /// <summary>Makes a scale whose colors stand out more from the page as the numbers rise. It takes its limits from the data.</summary>
    public static ColorScale LowToHigh() => _lowToHigh;

    /// <summary>Makes a scale from low to high with fixed limits.</summary>
    /// <typeparam name="T">The type of the limits.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static ColorScale LowToHigh<T>(Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(null, Domain.Create(domain, nameof(domain)), null, null);
    }

    /// <summary>Makes a scale with one color below a middle value, another above it and gray at it. It takes its limits from the data.</summary>
    /// <remarks>
    /// Use it where the sign of the difference matters, such as around zero for residuals. The limits always include the middle.
    /// Both sides change color at the same rate, so numbers equally far from the middle stand out equally. If one side is shorter,
    /// it does not reach its strongest color.
    /// </remarks>
    /// <typeparam name="T">The type of the middle value. Use the type of the numbers, because they are compared exactly.</typeparam>
    /// <param name="middle">The value that gets the gray color.</param>
    /// <exception cref="ArgumentException"><paramref name="middle"/> is not finite, or a scale cannot place its type.</exception>
    public static ColorScale Around<T>(T middle)
        where T : INumber<T>
    {
        return new(ColorMiddle.Create(middle, nameof(middle)), null, null, null);
    }

    /// <summary>Makes a scale around a middle value with fixed limits.</summary>
    /// <remarks>
    /// The limits can lie at different distances from the middle. It can be one of them, but preparation reports limits that leave
    /// it out.
    /// </remarks>
    /// <typeparam name="T">The type of the middle value and the limits.</typeparam>
    /// <param name="middle">The value that gets the gray color.</param>
    /// <param name="domain">The limits.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="middle"/> is not finite, <paramref name="domain"/> is empty or has an infinite limit, or a scale cannot place
    /// the type.
    /// </exception>
    public static ColorScale Around<T>(T middle, Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(ColorMiddle.Create(middle, nameof(middle)), Domain.Create(domain, nameof(domain)), null, null);
    }

    /// <summary>Returns a scale with this title beside its color bar.</summary>
    /// <remarks>
    /// A scale with no title takes the name of the columns with the numbers, if all those with a name have the same one. Give it an
    /// empty title to show none.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public ColorScale WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Middle, Domain, title, MissingLabel);
    }

    /// <summary>Returns a scale with this text in its key for missing values. The default is "Missing".</summary>
    /// <remarks>The key appears only if a point has a position and no number.</remarks>
    /// <exception cref="ArgumentException"><paramref name="label"/> is null, empty or only white space.</exception>
    public ColorScale WithMissingLabel(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return new(Middle, Domain, Title, label);
    }

    /// <summary>Says whether another scale has the same middle, typed limits, title and label for missing values.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is ColorScale other && Middle == other.Middle && Equals(Domain, other.Domain) && Title == other.Title
                && MissingLabel == other.MissingLabel);
    }

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Middle, Domain, Title, MissingLabel);
}
