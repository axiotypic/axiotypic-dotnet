// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// A value type with a closed set of known values: every valid value of the type
/// appears in <see cref="All"/>.
/// </summary>
/// <typeparam name="TSelf">The type that implements this interface.</typeparam>
/// <remarks>
/// Implement this interface only when validation rejects values outside the set.
/// Consumers treat <see cref="All"/> as exhaustive. OpenAPI schema
/// generation publishes the serialized form of each value as the schema's
/// <c>enum</c>; clients may reject other values. Implement the member
/// implicitly (as a public static property): it is discovered by reflection.
/// </remarks>
public interface IEnumeratedValue<TSelf>
    where TSelf : IEnumeratedValue<TSelf>
{
    /// <summary>
    /// Gets all known values of <typeparamref name="TSelf"/>.
    /// </summary>
    static abstract IReadOnlyCollection<TSelf> All { get; }
}
