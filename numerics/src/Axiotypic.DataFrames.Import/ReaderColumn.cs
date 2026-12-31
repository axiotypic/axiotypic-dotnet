// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;

namespace Axiotypic.DataFrames.Import;

internal abstract class ReaderColumn(int ordinal, ColumnBuffer buffer)
{
    internal int Ordinal { get; } = ordinal;
    internal ColumnBuffer Buffer { get; } = buffer;

    internal abstract FrameImportReason? Read(DbDataReader reader);

    internal abstract ValueTask<FrameImportReason?> ReadAsync(DbDataReader reader, CancellationToken cancellationToken);
}

internal sealed class ReaderColumn<TSource, T>(int ordinal, FieldInput<TSource, T> input)
    : ReaderColumn(ordinal, input.Buffer) where T : IEquatable<T>
{
    internal override FrameImportReason? Read(DbDataReader reader)
    {
        if (reader.IsDBNull(Ordinal))
        {
            return input.Buffer.Missing();
        }

        return HasBoundType(reader) ? input.Stage(reader.GetFieldValue<TSource>(Ordinal)) : FrameImportReason.WrongType;
    }

    internal override async ValueTask<FrameImportReason?> ReadAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var isNull = await reader.IsDBNullAsync(Ordinal, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (isNull)
        {
            return input.Buffer.Missing();
        }

        if (!HasBoundType(reader))
        {
            return FrameImportReason.WrongType;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var value = await reader.GetFieldValueAsync<TSource>(Ordinal, cancellationToken).ConfigureAwait(false);
        return input.Stage(value, cancellationToken);
    }

    // SQLite stores a type with each value, not with each column. Its driver reads text in a number column as 0, and
    // cuts 12.5 to 12 in a column that started with a whole number. Ask for the type first, because reading the value
    // can change it.
    private bool HasBoundType(DbDataReader reader) => reader.GetFieldType(Ordinal) == typeof(TSource);
}
