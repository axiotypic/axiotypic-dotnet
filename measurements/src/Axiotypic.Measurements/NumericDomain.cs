// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Measurements;

/// <summary>A closed interval of finite values compared in their original numeric type.</summary>
public sealed class NumericDomain<T> : IValueDomain<T> where T : notnull, INumber<T>
{
    /// <summary>Creates an inclusive interval. Equal endpoints define a singleton.</summary>
    /// <remarks>For a reference type, supply immutable endpoints. The domain retains both references.</remarks>
    /// <exception cref="ArgumentNullException">An endpoint is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An endpoint is not finite or the maximum is below the minimum.</exception>
    public NumericDomain(T minimum, T maximum)
    {
        ArgumentNullException.ThrowIfNull(minimum);
        ArgumentNullException.ThrowIfNull(maximum);
        if (!T.IsFinite(minimum))
        {
            throw new ArgumentOutOfRangeException(nameof(minimum));
        }

        if (!T.IsFinite(maximum) || maximum < minimum)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum));
        }

        Minimum = minimum;
        Maximum = maximum;
    }

    /// <summary>Inclusive lower bound.</summary>
    public T Minimum { get; }

    /// <summary>Inclusive upper bound.</summary>
    public T Maximum { get; }

    /// <inheritdoc/>
    public DomainKind Kind => DomainKind.Numeric;

    /// <inheritdoc/>
    public bool Contains(T value) => value is not null && T.IsFinite(value) && value >= Minimum && value <= Maximum;
}
