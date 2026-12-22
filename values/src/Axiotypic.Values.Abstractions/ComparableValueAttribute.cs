// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Marks a <see langword="struct"/> for source generation of a comparable value type
/// that wraps an underlying value and provides comparison, equality, formatting and parsing.
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class ComparableValueAttribute : ValueAttribute;
