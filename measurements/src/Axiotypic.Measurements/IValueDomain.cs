// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>An immutable, deterministic test of membership for stored values.</summary>
public interface IValueDomain<in T> where T : notnull
{
    /// <summary>The domain representation. Application implementations use <see cref="DomainKind.Custom"/>.</summary>
    DomainKind Kind { get; }

    /// <summary>Whether the stored value belongs to the domain.</summary>
    /// <remarks>Return false for a value outside the domain. Validation does not catch an exception.</remarks>
    bool Contains(T value);
}
