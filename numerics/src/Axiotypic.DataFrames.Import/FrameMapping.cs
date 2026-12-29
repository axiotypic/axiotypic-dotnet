// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

/// <summary>A reusable mapping. Each column call returns a new mapping. Each read owns its buffers.</summary>
/// <remarks>Selector and enumeration failures stop the read, including in reporting mode. So does input beyond the
/// record limit, which throws <see cref="InvalidOperationException"/>.</remarks>
public sealed class FrameMapping<TRow>
{
    private readonly ImmutableList<Func<int, RecordColumn>> _factories;
    private readonly ImmutableHashSet<string> _names;

    internal FrameMapping() : this([], ImmutableHashSet.Create<string>(StringComparer.Ordinal))
    {
    }

    private FrameMapping(ImmutableList<Func<int, RecordColumn>> factories, ImmutableHashSet<string> names)
    {
        _factories = factories;
        _names = names;
    }

    /// <summary>Selects a value of the column's type once per record.</summary>
    public FrameMapping<TRow> Column<T>(ColumnRef<T> column, Func<TRow, T?> selector) where T : IEquatable<T>
        => Column(column.Import(), selector);

    /// <summary>Applies the field rules after calling the selector once per record.</summary>
    public FrameMapping<TRow> Column<TSource, T>(ImportField<TSource, T> field, Func<TRow, TSource?> selector) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(selector);
        return Add(field.Name, maxLength =>
        {
            var input = field.CreateInput(maxLength);
            return new(input.Buffer, (row, token) => input.Stage(selector(row), token));
        });
    }

    /// <summary>Applies the field's null rule when the selected nullable value is absent.</summary>
    public FrameMapping<TRow> NullableColumn<TSource, T>(ImportField<TSource, T> field, Func<TRow, TSource?> selector)
        where TSource : struct where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(selector);
        return Add(field.Name, maxLength =>
        {
            var input = field.CreateInput(maxLength);
            return new(input.Buffer, (row, token) =>
            {
                var selected = selector(row);
                if (selected is { } value)
                {
                    return input.Stage(value, token);
                }

                token.ThrowIfCancellationRequested();
                return input.Buffer.Missing();
            });
        });
    }

    /// <summary>Stops at the first invalid field in a single pass through the source.</summary>
    public ReadOnlyDataFrame Read(IEnumerable<TRow> records, FrameImportOptions? options = null)
        => Collect(records, options ?? FrameImportOptions.Default, report: false).Freeze();

    /// <summary>Skips invalid records and reports field errors in a single pass through the source.</summary>
    public FrameImportResult ReadWithReport(IEnumerable<TRow> records, FrameImportOptions? options = null)
        => Collect(records, options ?? FrameImportOptions.Default, report: true).Report();

    /// <summary>Stops at the first invalid field in a single pass through the source.</summary>
    public async Task<ReadOnlyDataFrame> ReadAsync(IAsyncEnumerable<TRow> records, CancellationToken cancellationToken)
        => (await CollectAsync(records, FrameImportOptions.Default, report: false, cancellationToken).ConfigureAwait(false)).Freeze();

    /// <summary>Stops at the first invalid field in a single pass through the source.</summary>
    public async Task<ReadOnlyDataFrame> ReadAsync(IAsyncEnumerable<TRow> records, FrameImportOptions? options, CancellationToken cancellationToken)
        => (await CollectAsync(records, options ?? FrameImportOptions.Default, report: false, cancellationToken).ConfigureAwait(false)).Freeze();

    /// <summary>Skips invalid records and reports field errors in a single pass through the source.</summary>
    public async Task<FrameImportResult> ReadWithReportAsync(IAsyncEnumerable<TRow> records, CancellationToken cancellationToken)
        => (await CollectAsync(records, FrameImportOptions.Default, report: true, cancellationToken).ConfigureAwait(false)).Report();

    /// <summary>Skips invalid records and reports field errors in a single pass through the source.</summary>
    public async Task<FrameImportResult> ReadWithReportAsync(IAsyncEnumerable<TRow> records, FrameImportOptions? options, CancellationToken cancellationToken)
        => (await CollectAsync(records, options ?? FrameImportOptions.Default, report: true, cancellationToken).ConfigureAwait(false)).Report();

    /// <summary>Reads owned frames of up to <paramref name="batchSize"/> rows using the default import limits.</summary>
    /// <inheritdoc cref="ReadBatchesAsync(IAsyncEnumerable{TRow}, int, FrameImportOptions, CancellationToken)"/>
    public IAsyncEnumerable<ReadOnlyDataFrame> ReadBatchesAsync(IAsyncEnumerable<TRow> records, int batchSize,
        CancellationToken cancellationToken) =>
        ReadBatchesAsync(records, batchSize, null, cancellationToken);

    /// <summary>Reads records once, yielding owned, nonempty frames in input order.</summary>
    /// <remarks>Enumeration disposes the source enumerator even on an early stop. Limits and record indices span
    /// all batches. A failure or cancellation discards the unfinished batch and leaves earlier frames valid.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The batch size is outside [1, Array.MaxLength].</exception>
    /// <exception cref="FrameImportException">A record contains an invalid field.</exception>
    public async IAsyncEnumerable<ReadOnlyDataFrame> ReadBatchesAsync(IAsyncEnumerable<TRow> records, int batchSize,
        FrameImportOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        ImportSession.ValidateBatchSize(batchSize);
        cancellationToken.ThrowIfCancellationRequested();
        var (session, columns) = Bind(options ?? FrameImportOptions.Default, report: false);
        await foreach (var row in records.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            StageRow(row, session, columns, cancellationToken);
            if (session.Count == batchSize)
            {
                yield return session.Freeze();
                // Do not request another record from a source that ignores the token.
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (session.Count > 0)
        {
            yield return session.Freeze();
        }
    }

    private FrameMapping<TRow> Add(string name, Func<int, RecordColumn> factory)
    {
        if (_names.Contains(name))
        {
            throw new ArgumentException($"Repeated destination column '{MessageText.Describe(name)}'.", nameof(name));
        }

        return new(_factories.Add(factory), _names.Add(name));
    }

    private ImportSession Collect(IEnumerable<TRow> records, FrameImportOptions options, bool report)
    {
        ArgumentNullException.ThrowIfNull(records);
        var (session, columns) = Bind(options, report);
        // In strict mode a successful read retains every row. The count is only a hint.
        if (!report && records.TryGetNonEnumeratedCount(out int count) && count > 0 && count <= options.MaxRows)
        {
            foreach (var column in columns)
            {
                column.Buffer.Reserve(count);
            }
        }

        foreach (var row in records)
        {
            StageRow(row, session, columns);
        }

        return session;
    }

    private async Task<ImportSession> CollectAsync(IAsyncEnumerable<TRow> records, FrameImportOptions options,
        bool report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(records);
        cancellationToken.ThrowIfCancellationRequested();
        var (session, columns) = Bind(options, report);
        await foreach (var row in records.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            StageRow(row, session, columns, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return session;
    }

    private (ImportSession Session, RecordColumn[] Columns) Bind(FrameImportOptions options, bool report)
    {
        options.Validate(_factories.Count);
        var columns = _factories.Select(create => create(options.MaxFieldLength)).ToArray();
        return (new(columns.Select(column => column.Buffer).ToArray(), options, "records", report), columns);
    }

    private static void StageRow(TRow row, ImportSession session, RecordColumn[] columns, CancellationToken cancellationToken = default)
    {
        session.BeginRecord();
        foreach (var column in columns)
        {
            var error = column.Stage(row, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            session.Check(column.Buffer, error);
        }

        session.Commit();
    }

    private sealed record RecordColumn(ColumnBuffer Buffer, Func<TRow, CancellationToken, FrameImportReason?> Stage);
}
