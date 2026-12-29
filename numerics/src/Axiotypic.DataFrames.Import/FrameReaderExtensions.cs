// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

/// <summary>Reads the current result set once, starting before the first record. The caller owns the reader.</summary>
/// <remarks>Binding and provider errors stop the read. A schema that does not fit the reader, or a reader wider than the
/// column limit, throws <see cref="ArgumentException"/> before the first row. Input beyond the record limit throws
/// <see cref="InvalidOperationException"/>. No method advances to the next result set.</remarks>
public static class FrameReaderExtensions
{
    /// <summary>Stops at the first invalid field in the current result set. Leaves the reader open.</summary>
    public static ReadOnlyDataFrame ReadFrame(this DbDataReader reader, FrameSchema schema, FrameImportOptions? options = null)
        => Collect(reader, schema, options ?? FrameImportOptions.Default, report: false).Freeze();

    /// <summary>Skips invalid records and reports field errors in the current result set. Leaves the reader open.</summary>
    public static FrameImportResult ReadWithReport(this DbDataReader reader, FrameSchema schema, FrameImportOptions? options = null)
        => Collect(reader, schema, options ?? FrameImportOptions.Default, report: true).Report();

    /// <summary>Stops at the first invalid field in the current result set. Leaves the reader open.</summary>
    public static async Task<ReadOnlyDataFrame> ReadFrameAsync(this DbDataReader reader, FrameSchema schema, CancellationToken cancellationToken)
        => (await CollectAsync(reader, schema, FrameImportOptions.Default, report: false, cancellationToken).ConfigureAwait(false)).Freeze();

    /// <summary>Stops at the first invalid field in the current result set. Leaves the reader open.</summary>
    public static async Task<ReadOnlyDataFrame> ReadFrameAsync(this DbDataReader reader, FrameSchema schema, FrameImportOptions? options, CancellationToken cancellationToken)
        => (await CollectAsync(reader, schema, options ?? FrameImportOptions.Default, report: false, cancellationToken).ConfigureAwait(false)).Freeze();

    /// <summary>Skips invalid records and reports field errors in the current result set. Leaves the reader open.</summary>
    public static async Task<FrameImportResult> ReadWithReportAsync(this DbDataReader reader, FrameSchema schema, CancellationToken cancellationToken)
        => (await CollectAsync(reader, schema, FrameImportOptions.Default, report: true, cancellationToken).ConfigureAwait(false)).Report();

    /// <summary>Skips invalid records and reports field errors in the current result set. Leaves the reader open.</summary>
    public static async Task<FrameImportResult> ReadWithReportAsync(this DbDataReader reader, FrameSchema schema, FrameImportOptions? options, CancellationToken cancellationToken)
        => (await CollectAsync(reader, schema, options ?? FrameImportOptions.Default, report: true, cancellationToken).ConfigureAwait(false)).Report();

    /// <summary>Reads owned frames of up to <paramref name="batchSize"/> rows using the default import limits.</summary>
    /// <inheritdoc cref="ReadBatchesAsync(DbDataReader, FrameSchema, int, FrameImportOptions, CancellationToken)"/>
    public static IAsyncEnumerable<ReadOnlyDataFrame> ReadBatchesAsync(this DbDataReader reader, FrameSchema schema,
        int batchSize, CancellationToken cancellationToken) =>
        reader.ReadBatchesAsync(schema, batchSize, null, cancellationToken);

    /// <summary>Reads the current result set once, yielding owned, nonempty frames in input order.</summary>
    /// <remarks>Binds the schema once and leaves the reader open. A full batch does not consume the next row.
    /// Limits and record indices span all batches. A failure or cancellation discards the unfinished batch
    /// and leaves earlier frames valid.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The batch size is outside [1, Array.MaxLength].</exception>
    /// <exception cref="FrameImportException">A record contains an invalid field.</exception>
    public static async IAsyncEnumerable<ReadOnlyDataFrame> ReadBatchesAsync(this DbDataReader reader, FrameSchema schema,
        int batchSize, FrameImportOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ImportSession.ValidateBatchSize(batchSize);
        cancellationToken.ThrowIfCancellationRequested();
        var (session, columns) = Bind(reader, schema, options ?? FrameImportOptions.Default, report: false);
        int count;
        do
        {
            await FillAsync(reader, columns, session, batchSize, cancellationToken).ConfigureAwait(false);
            count = session.Count;
            if (count > 0)
            {
                yield return session.Freeze();
            }
        }
        while (count == batchSize);
    }

    private static ImportSession Collect(DbDataReader reader, FrameSchema schema, FrameImportOptions options, bool report)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var (session, columns) = Bind(reader, schema, options, report);
        while (reader.Read())
        {
            session.BeginRecord();
            foreach (var column in columns)
            {
                session.Check(column.Buffer, column.Read(reader));
            }

            session.Commit();
        }

        return session;
    }

    private static async Task<ImportSession> CollectAsync(DbDataReader reader, FrameSchema schema, FrameImportOptions options,
        bool report, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(reader);
        var (session, columns) = Bind(reader, schema, options, report);
        await FillAsync(reader, columns, session, int.MaxValue, cancellationToken).ConfigureAwait(false);
        return session;
    }

    private static async ValueTask FillAsync(DbDataReader reader, ReaderColumn[] columns, ImportSession session,
        int batchSize, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (session.Count < batchSize && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            session.BeginRecord();
            foreach (var column in columns)
            {
                var error = await column.ReadAsync(reader, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                session.Check(column.Buffer, error);
            }

            session.Commit();
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static (ImportSession Session, ReaderColumn[] Columns) Bind(DbDataReader reader, FrameSchema schema,
        FrameImportOptions options, bool report)
    {
        ArgumentNullException.ThrowIfNull(schema);
        options.Validate(schema.Fields.Count);
        int width = reader.FieldCount;
        options.Validate(width);
        var bindings = InputColumns.Bind(schema, width, reader.GetName);
        var buffers = new ColumnBuffer[bindings.Length];
        var columns = new ReaderColumn[buffers.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            var (field, ordinal) = bindings[i];
            var column = schema.Fields[i];
            var type = reader.GetFieldType(ordinal)
                ?? throw new ArgumentException(
                    $"The reader reported no type for input column {ordinal} ('{MessageText.Describe(column.Name)}').",
                    nameof(schema));
            columns[i] = field.TryBind(ordinal, type, options.MaxFieldLength)
                ?? throw new ArgumentException(
                    $"Input column {ordinal} has type {type}. "
                    + $"Field '{MessageText.Describe(column.Name)}' expects {field.ExpectedInput}.",
                    nameof(schema));
            buffers[i] = columns[i].Buffer;
        }

        // SequentialAccess requires increasing input ordinals. Keep the buffers in schema order.
        Array.Sort(columns, static (left, right) => left.Ordinal.CompareTo(right.Ordinal));
        return (new(buffers, options, "reader", report), columns);
    }
}
