// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>Says how a panel places values along one side. An axis never changes, and threads can share one.</summary>
/// <remarks>Two axes are equal when they have the same kind, direction, title and typed limits.</remarks>
public sealed class Axis
{
    private static readonly Axis _linear = new(null, null);

    private Axis(Domain? domain, string? title, bool reversed = false, bool categorical = false)
    {
        Domain = domain;
        Reversed = reversed;
        Categorical = categorical;
        Title = title;
    }

    internal bool Reversed { get; }

    internal bool Categorical { get; }

    /// <summary>Makes an axis with one equally spaced position per category, in declared or first appearance order.</summary>
    public static Axis Category() => new(null, null, categorical: true);

    /// <summary>Returns the axis with its direction reversed. Applying this twice restores the original direction.</summary>
    public Axis Reverse() => new(Domain, Title, !Reversed, Categorical);

    /// <summary>Gets the limits, or null when they come from the data.</summary>
    internal Domain? Domain { get; }

    internal string? Title { get; }

    /// <summary>Makes a linear axis that takes its limits from the data.</summary>
    public static Axis Linear()
    {
        return _linear;
    }

    /// <summary>Makes a linear axis with fixed limits.</summary>
    /// <typeparam name="T">The type of the limits.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static Axis Linear<T>(Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(Domain.Create(domain, nameof(domain)), null);
    }

    /// <summary>Returns an axis with this title and the same limits.</summary>
    /// <remarks>
    /// An axis with no title takes the name of its columns, if all those with a name have the same one. Give it an empty title
    /// to show none.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Axis WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Domain, title, Reversed, Categorical);
    }

    /// <summary>Says whether another axis has the same title and the same limits, in the same number type.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Axis other && Reversed == other.Reversed && Categorical == other.Categorical
                && Title == other.Title && Equals(Domain, other.Domain));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Title, Domain, Reversed, Categorical);
    }
}
