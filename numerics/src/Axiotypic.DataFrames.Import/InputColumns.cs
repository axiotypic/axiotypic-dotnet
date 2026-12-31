// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

// Resolve input positions before either adapter consumes a data row.
internal static class InputColumns
{
    internal static (IReaderField Field, int Ordinal)[] Bind(FrameSchema schema, int width, Func<int, string?> getName)
    {
        var positions = new ColumnNameIndex(width);
        for (int i = 0; i < width; i++)
        {
            positions.Add(getName(i), i);
        }

        var used = new HashSet<int>();
        var bindings = new (IReaderField, int)[schema.Fields.Count];
        for (int i = 0; i < bindings.Length; i++)
        {
            var column = schema.Fields[i];
            var field = FieldTypes.Resolve(column);
            int ordinal = field.Ordinal ?? ResolveName(field.SourceName ?? column.Name, column.Name);
            if (ordinal >= width)
            {
                throw new ArgumentException(
                    $"Input ordinal {ordinal} for '{MessageText.Describe(column.Name)}' is outside the "
                    + $"{width} input columns.",
                    nameof(schema));
            }

            if (!used.Add(ordinal))
            {
                throw new ArgumentException($"More than one field requests input column {ordinal}.", nameof(schema));
            }

            bindings[i] = (field, ordinal);
        }

        return bindings;

        int ResolveName(string source, string destination)
        {
            if (!positions.TryFind(source, out var match))
            {
                throw new ArgumentException(
                    $"The input has no column '{MessageText.Describe(source)}' "
                    + $"for field '{MessageText.Describe(destination)}'.",
                    nameof(schema));
            }

            if (match.Second is { } second)
            {
                throw new ArgumentException(
                    $"Input columns {match.First} and {second} both have the name '{MessageText.Describe(source)}'. "
                    + $"Specify an ordinal for '{MessageText.Describe(destination)}'.",
                    nameof(schema));
            }

            return match.First;
        }
    }
}
