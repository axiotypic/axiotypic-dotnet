// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// Type-erased marker interface implemented by both
/// <see cref="ValueLabelCollection"/> and <see cref="ReadOnlyValueLabelCollection"/>.
/// Lets callers receive either kind without knowing the element type.
/// </summary>
#pragma warning disable CA1040 // Avoid empty interfaces
public interface IReadOnlyValueLabelCollection
#pragma warning restore CA1040 // Avoid empty interfaces
{
}
