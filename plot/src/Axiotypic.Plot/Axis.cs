// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>Says how a panel places values along one side. An axis never changes, and threads can share one.</summary>
/// <remarks>Two axes are equal when they have the same kind, direction, title and typed limits.</remarks>
public sealed class Axis
{
    private static readonly Axis _linear = new(null, null);

    private Axis(Domain? domain, string? title, bool reversed = false, ScaleKind kind = ScaleKind.Linear)
    {
        Domain = domain;
        Reversed = reversed;
        Kind = kind;
        Title = title;
    }

    internal bool Reversed { get; }

    internal ScaleKind Kind { get; }

    internal bool Categorical => Kind == ScaleKind.Category;

    /// <summary>Makes an axis with one equally spaced position per category, in declared or first appearance order.</summary>
    public static Axis Category() => new(null, null, kind: ScaleKind.Category);

    /// <summary>Makes a UTC time axis with calendar ticks and limits from the data.</summary>
    /// <remarks>Use DateTimeOffset, DateTime of kind Utc or DateTime64. Equal instants share a position.</remarks>
    public static Axis Utc() => new(null, null, kind: ScaleKind.Utc);

    /// <summary>Makes a UTC time axis with fixed inclusive limits. Use <see cref="Reverse"/> to reverse its direction.</summary>
    /// <remarks>Each limit can be a DateTimeOffset, a DateTime of kind Utc or a DateTime64.</remarks>
    /// <exception cref="ArgumentException">A limit is not an instant or the end does not follow the start.</exception>
    public static Axis Utc<TStart, TEnd>(TStart start, TEnd end)
        where TStart : struct
        where TEnd : struct
    {
        // Infer the two types independently. Otherwise a mixed pair can silently convert a wall time
        // to DateTimeOffset with the local machine's offset before we have a chance to reject it.
        var first = UtcInstant.Ticks(start, nameof(start));
        var last = UtcInstant.Ticks(end, nameof(end));
        if (last <= first)
        {
            throw new ArgumentException("The end of a UTC axis must be later than its start.", nameof(end));
        }

        return new(new Domain<long>(new(first, last)), null, kind: ScaleKind.Utc);
    }

    /// <summary>Returns the axis with its direction reversed. Applying this twice restores the original direction.</summary>
    public Axis Reverse() => new(Domain, Title, !Reversed, Kind);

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

    /// <summary>Makes a base-10 logarithmic axis that takes its limits from positive data.</summary>
    public static Axis Log10() => new(null, null, kind: ScaleKind.Log10);

    /// <summary>Makes a base-10 logarithmic axis. Preparation checks that the limits and data are positive.</summary>
    /// <typeparam name="T">The type of the limits.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static Axis Log10<T>(Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(Domain.Create(domain, nameof(domain)), null, kind: ScaleKind.Log10);
    }

    /// <summary>Makes a square-root axis that takes its limits from nonnegative data.</summary>
    public static Axis SquareRoot() => new(null, null, kind: ScaleKind.SquareRoot);

    /// <summary>Makes a square-root axis. Preparation checks that the limits and data are nonnegative.</summary>
    /// <typeparam name="T">The type of the limits.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static Axis SquareRoot<T>(Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(Domain.Create(domain, nameof(domain)), null, kind: ScaleKind.SquareRoot);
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
        return new(Domain, title, Reversed, Kind);
    }

    /// <summary>Says whether another axis has the same kind, direction, title and typed limits.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Axis other && Reversed == other.Reversed && Kind == other.Kind
                && Title == other.Title && Equals(Domain, other.Domain));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Title, Domain, Reversed, Kind);
    }
}
