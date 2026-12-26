// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Marks a <see langword="struct"/> for source generation of an addable value type
/// that wraps an underlying value and provides arithmetic addition, subtraction,
/// increment and decrement operations.
/// </summary>
/// <remarks>
/// The generated operators use checked arithmetic. Integer and decimal overflow throw <see cref="OverflowException"/>.
/// Floating-point operations can still return infinity or NaN. A result that fails validation throws
/// <see cref="ArgumentOutOfRangeException"/>. Negation of an unsigned built-in type throws <see cref="NotImplementedException"/>.
/// </remarks>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class AddableValueAttribute : ValueAttribute;
