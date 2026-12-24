// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>Says how a panel places values along one side. An axis never changes, and threads can share one.</summary>
/// <remarks>Two axes are equal when they are of the same kind and have the same title and the same limits, in the same number type.</remarks>
public sealed class Axis
{
    private static readonly Axis _linear = new(ScaleKind.Linear, null, null);
    private static readonly Axis _category = new(ScaleKind.Category, null, null);

    private Axis(ScaleKind kind, Domain? domain, string? title)
    {
        Kind = kind;
        Domain = domain;
        Title = title;
    }

    internal ScaleKind Kind { get; }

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
        return new(ScaleKind.Linear, Domain.Create(domain, nameof(domain)), null);
    }

    /// <summary>Makes an axis that gives each category a band of the same width.</summary>
    /// <remarks>
    /// The first layer sets the categories and their order. A series that declares its categories gives all of them, in the
    /// declared order. Other values are in the order in which they first appear. A category can have any type.
    /// Ordinal and nominal categories differ only in where their order comes from. Both are evenly spaced, because the distance
    /// between two ranks means nothing.
    /// </remarks>
    public static Axis Category()
    {
        return _category;
    }

    /// <summary>Returns an axis of the same kind with this title and the same limits.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Axis WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Kind, Domain, title);
    }

    /// <summary>Says whether another axis is of the same kind and has the same title and the same limits, in the same number type.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Axis other && Kind == other.Kind && Title == other.Title && Equals(Domain, other.Domain));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Kind, Title, Domain);
    }
}
