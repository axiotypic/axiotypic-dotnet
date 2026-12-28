// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;

namespace Axiotypic.Numerics.Data;

/// <summary>Reads the current result set once, starting before the first record. The caller owns the reader.</summary>
/// <remarks>Binding and provider errors stop the read. No method advances to the next result set.</remarks>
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
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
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
        return session;
    }

    private static (ImportSession Session, ReaderColumn[] Columns) Bind(DbDataReader reader, FrameSchema schema,
        FrameImportOptions options, bool report)
    {
        ArgumentNullException.ThrowIfNull(schema);
        options.Validate(schema.Fields.Count);
        int width = reader.FieldCount;
        options.Validate(width);
        var positions = new Dictionary<string, int>(width, StringComparer.Ordinal);
        for (int i = 0; i < width; i++)
        {
            string name = reader.GetName(i);
            if (!positions.TryAdd(name, i))
            {
                positions[name] = -1;
            }
        }

        var used = new HashSet<int>();
        var buffers = new ColumnBuffer[schema.Fields.Count];
        var columns = new ReaderColumn[buffers.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            var column = schema.Fields[i];
            var field = FieldTypes.Resolve(column);
            string name = field.SourceName ?? column.Name;
            int ordinal = field.Ordinal ?? positions.GetValueOrDefault(name, -1);
            if ((uint)ordinal >= (uint)width)
            {
                throw new ArgumentException($"Expected one input column for '{column.Name}'. Check the source name or ordinal.", nameof(schema));
            }

            if (!used.Add(ordinal))
            {
                throw new ArgumentException($"More than one field requests input column {ordinal}.", nameof(schema));
            }

            columns[i] = field.Bind(ordinal, reader.GetFieldType(ordinal), options.MaxFieldLength);
            buffers[i] = columns[i].Buffer;
        }

        // SequentialAccess requires increasing input ordinals. Keep the buffers in schema order.
        Array.Sort(columns, static (left, right) => left.Ordinal.CompareTo(right.Ordinal));
        return (new(buffers, options, "reader", report), columns);
    }
}
