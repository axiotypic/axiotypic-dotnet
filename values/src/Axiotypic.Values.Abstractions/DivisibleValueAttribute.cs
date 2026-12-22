// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Marks a <see langword="struct"/> for source generation of a divisible value type
/// that wraps an underlying value and provides division, multiplication and modulus
/// operations in addition to those provided by <see cref="AddableValueAttribute"/>.
/// </summary>
/// <remarks>
/// The operators are checked and their results validated, as <see cref="AddableValueAttribute"/> describes.
/// </remarks>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class DivisibleValueAttribute : ValueAttribute;
