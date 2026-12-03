// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// A mutable, untyped set of distinct categories. Use the generic
/// <see cref="ICategorySet{T}"/> when the element type is known at compile time.
/// </summary>
public interface ICategorySet : IReadOnlyCategorySet
{
}

/// <summary>
/// A mutable set of distinct category values of type <typeparamref name="T"/>.
/// Backs categorical data on <see cref="Series{T}"/> and similar structures.
/// </summary>
/// <typeparam name="T">The category element type.</typeparam>
public interface ICategorySet<T>
    : ICategorySet,
      IReadOnlyCategorySet<T>,
      ISet<T>
    where T : IEquatable<T>
{

}
