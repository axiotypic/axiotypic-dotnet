// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Marks a <see langword="struct"/> for source generation of an addable value type
/// that wraps an underlying value and provides arithmetic addition, subtraction,
/// increment and decrement operations.
/// </summary>
/// <remarks>
/// The operators are checked: one that overflows the underlying type throws <see cref="OverflowException"/>. One whose
/// result is not a valid value throws <see cref="ArgumentOutOfRangeException"/>.
/// </remarks>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class AddableValueAttribute : ValueAttribute;
