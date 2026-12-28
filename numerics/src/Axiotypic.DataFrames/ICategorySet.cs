// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// A mutable, untyped set of distinct categories. Use the generic
/// <see cref="ICategorySet{T}"/> when the element type is known at compile time.
/// </summary>
public interface ICategorySet : IReadOnlyCategorySet
{
}
