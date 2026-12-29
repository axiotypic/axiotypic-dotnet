// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

/// <summary>
/// Type-erased base for <see cref="ValueLabelCollection{T}"/>. Most callers
/// should work with the generic form; the non-generic base exists primarily
/// for serialization.
/// </summary>
[JsonConverter(typeof(ValueLabelCollectionJsonConverter))]
public abstract class ValueLabelCollection : IReadOnlyValueLabelCollection
{
    /// <summary>Initializes the base class.</summary>
    protected internal ValueLabelCollection()
    {
    }

    // Virtual, not abstract, because a class outside this assembly can derive from this one.
    internal virtual ReadOnlyValueLabelCollection ToReadOnly()
    {
        throw new NotSupportedException();
    }
}
