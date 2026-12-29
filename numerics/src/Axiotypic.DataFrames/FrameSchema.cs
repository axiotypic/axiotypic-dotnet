// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>An ordered set of column requirements. Names are unique under ordinal comparison.</summary>
public sealed class FrameSchema
{
    private readonly Dictionary<string, int> _positions;

    private FrameSchema(IFrameField[] fields)
    {
        _positions = new(fields.Length, StringComparer.Ordinal);
        var copy = new ColumnRef[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            ArgumentNullException.ThrowIfNull(field, nameof(fields));
            var name = field.Name;
            var type = field.ItemType;
            ArgumentException.ThrowIfNullOrWhiteSpace(name, nameof(fields));
            ArgumentNullException.ThrowIfNull(type, nameof(fields));
            if (!Series.TryGetDataType(type, out var dataType))
            {
                throw new ArgumentException($"Field {i} has unsupported element type {type}.", nameof(fields));
            }

            if (!_positions.TryAdd(name, i))
            {
                throw new ArgumentException(
                    $"Fields {_positions[name]} and {i} have the same name '{MessageText.Describe(name)}'.",
                    nameof(fields));
            }

            // A field from another library can change after this call.
            copy[i] = field as ColumnRef ?? Series.CreateColumnReference(name, dataType);
        }

        // A read-only wrapper would let a caller replace a field through ICollection.SyncRoot.
        Fields = ImmutableCollectionsMarshal.AsImmutableArray(copy);
    }

    /// <summary>Gets the required names and types in declaration order.</summary>
    public IReadOnlyList<ColumnRef> Fields { get; }

    /// <summary>Copies the names and element types. The array and custom field objects remain the caller's.</summary>
    /// <exception cref="ArgumentNullException">The array, a field, a name or a type is null.</exception>
    /// <exception cref="ArgumentException">A name is blank or repeated, or the element type is unsupported.</exception>
    public static FrameSchema Create(params IFrameField[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return new(fields);
    }

    internal bool TryGetPosition(string name, out int position) => _positions.TryGetValue(name, out position);
}
