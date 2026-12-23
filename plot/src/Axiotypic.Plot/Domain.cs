// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>The limits of an axis or of a line, in the caller's own number type.</summary>
internal abstract record Domain
{
    /// <summary>Checks a range and keeps its exact limits.</summary>
    /// <exception cref="ArgumentException">The range is empty, or a limit is infinite.</exception>
    public static Domain<T> Create<T>(Range<T> range, string parameter)
        where T : INumber<T>, IMinMaxValue<T>
    {
        if (range.IsEmpty)
        {
            throw new ArgumentException("The domain is empty. Give it a start and an end.", parameter);
        }

        return T.IsFinite(range.Start) && T.IsFinite(range.End)
            ? new(range)
            : throw new ArgumentException("The domain needs a finite start and a finite end.", parameter);
    }
}

/// <inheritdoc cref="Domain"/>
internal sealed record Domain<T>(Range<T> Range) : Domain
    where T : INumber<T>, IMinMaxValue<T>;
