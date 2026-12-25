// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>Says how a panel places values along one side. An axis never changes, and threads can share one.</summary>
/// <remarks>Two axes are equal when they have the same title, direction and limits, with the limits in the same number type.</remarks>
public sealed class Axis
{
    private static readonly Axis _linear = new(null, null, false);

    private Axis(Domain? domain, string? title, bool isReversed)
    {
        Domain = domain;
        Title = title;
        IsReversed = isReversed;
    }

    /// <summary>Gets the limits, or null when they come from the data.</summary>
    internal Domain? Domain { get; }

    internal string? Title { get; }

    /// <summary>Gets whether the axis starts with its largest value.</summary>
    internal bool IsReversed { get; }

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
        return new(Domain.Create(domain, nameof(domain)), null, false);
    }

    /// <summary>Returns an axis with this title, and otherwise the same.</summary>
    /// <remarks>
    /// An axis with no title takes the name of its columns, if all those with a name have the same one. Give it an empty title
    /// to show none.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Axis WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Domain, title, IsReversed);
    }

    /// <summary>
    /// Returns an axis that runs from its largest value to its smallest, and is otherwise the same. The largest value is on the left
    /// of a horizontal axis and at the bottom of a vertical one.
    /// </summary>
    /// <remarks>The limits stay in order, with the smaller one first. Reversing a reversed axis does not turn it back.</remarks>
    public Axis Reversed()
    {
        return new(Domain, Title, true);
    }

    /// <summary>Says whether another axis has the same title, direction and limits, with the limits in the same number type.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Axis other && Title == other.Title && IsReversed == other.IsReversed && Equals(Domain, other.Domain));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Title, IsReversed, Domain);
    }
}
