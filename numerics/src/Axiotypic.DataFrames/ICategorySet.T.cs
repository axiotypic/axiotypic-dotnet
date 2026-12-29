// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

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
