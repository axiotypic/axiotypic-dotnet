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
/// Consumers may treat <see cref="All"/> as exhaustive when publishing a schema.
/// Use a public static property so reflection-based consumers can discover it.
/// </remarks>
public interface IEnumeratedValue<TSelf>
    where TSelf : IEnumeratedValue<TSelf>
{
    /// <summary>
    /// Gets all known values of <typeparamref name="TSelf"/>.
    /// </summary>
    static abstract IReadOnlyCollection<TSelf> All { get; }
}
