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
    internal override FrameImportReason? Read(DbDataReader reader) =>
        reader.IsDBNull(Ordinal) ? input.Buffer.Missing() : input.Stage(reader.GetFieldValue<TSource>(Ordinal));

    internal override async ValueTask<FrameImportReason?> ReadAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var isNull = await reader.IsDBNullAsync(Ordinal, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (isNull)
        {
            return input.Buffer.Missing();
        }

        var value = await reader.GetFieldValueAsync<TSource>(Ordinal, cancellationToken).ConfigureAwait(false);
        return input.Stage(value, cancellationToken);
    }
}
