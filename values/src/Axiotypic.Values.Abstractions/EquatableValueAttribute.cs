// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Marks a <see langword="struct"/> for source generation of an equatable value type
/// that wraps an underlying value and provides equality, formatting and parsing.
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class EquatableValueAttribute : ValueAttribute;
