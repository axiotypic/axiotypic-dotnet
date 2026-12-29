// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Csv;

/// <summary>Reads and writes headered UTF-8 CSV. The caller owns the stream, even on failure.</summary>
/// <remarks>A schema that does not fit the header throws <see cref="ArgumentException"/>. A missing or overlong header,
/// broken quoting, invalid UTF-8 and input beyond the column or byte limit throw <see cref="InvalidDataException"/>.
/// Input beyond the record limit throws <see cref="InvalidOperationException"/>, as it does for records and database
/// readers. None of these returns an unfinished frame.</remarks>
public static partial class CsvFrames
{
    /// <summary>Reads one frame, stopping at the first invalid field or record.</summary>
    public static ReadOnlyDataFrame ReadFrame(Stream stream, FrameSchema schema, CsvOptions? options = null) =>
        Collect(stream, schema, options, report: false).Freeze();

    /// <summary>Skips invalid records and reports field errors. Syntax, input and limit failures stop the read.</summary>
    public static FrameImportResult ReadWithReport(Stream stream, FrameSchema schema, CsvOptions? options = null) =>
        Collect(stream, schema, options, report: true).Report();

    /// <summary>Reads one frame asynchronously with the invariant defaults.</summary>
    public static Task<ReadOnlyDataFrame> ReadFrameAsync(Stream stream, FrameSchema schema, CancellationToken cancellationToken) =>
        ReadFrameAsync(stream, schema, null, cancellationToken);

    /// <summary>Reads one frame asynchronously, stopping at the first invalid record.</summary>
    public static async Task<ReadOnlyDataFrame> ReadFrameAsync(Stream stream, FrameSchema schema, CsvOptions? options,
        CancellationToken cancellationToken) =>
        (await CollectAsync(stream, schema, options, report: false, cancellationToken).ConfigureAwait(false)).Freeze();

    /// <summary>Reads and reports invalid records asynchronously with the invariant defaults.</summary>
    public static Task<FrameImportResult> ReadWithReportAsync(Stream stream, FrameSchema schema, CancellationToken cancellationToken) =>
        ReadWithReportAsync(stream, schema, null, cancellationToken);

    /// <summary>Skips invalid records and reports errors in input order. Cancellation returns no partial result.</summary>
    public static async Task<FrameImportResult> ReadWithReportAsync(Stream stream, FrameSchema schema, CsvOptions? options,
        CancellationToken cancellationToken) =>
        (await CollectAsync(stream, schema, options, report: true, cancellationToken).ConfigureAwait(false)).Report();

    /// <summary>Reads owned frames of up to <paramref name="batchSize"/> rows using the invariant defaults.</summary>
    /// <inheritdoc cref="ReadBatchesAsync(Stream, FrameSchema, int, CsvOptions, CancellationToken)"/>
    public static IAsyncEnumerable<ReadOnlyDataFrame> ReadBatchesAsync(Stream stream, FrameSchema schema,
        int batchSize, CancellationToken cancellationToken) =>
        ReadBatchesAsync(stream, schema, batchSize, null, cancellationToken);

    /// <summary>Reads the header once and yields owned, nonempty frames in file order.</summary>
    /// <remarks>Limits, record indices and line numbers span all batches. Failure or cancellation discards the
    /// unfinished batch. Earlier frames stay valid. The stream stays open but may have buffered bytes past
    /// the last returned record. Do not use its position to resume reading.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The batch size is outside [1, Array.MaxLength].</exception>
    /// <exception cref="FrameImportException">A record contains an invalid field or has the wrong width.</exception>
    public static async IAsyncEnumerable<ReadOnlyDataFrame> ReadBatchesAsync(Stream stream, FrameSchema schema,
        int batchSize, CsvOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ImportSession.ValidateBatchSize(batchSize);
        var (records, input) = await OpenAsync(stream, schema, options, report: false, cancellationToken).ConfigureAwait(false);
        while (await records.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            input.Append(records, cancellationToken);
            if (input.Session.Count == batchSize)
            {
                yield return input.Session.Freeze();
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (input.Session.Count > 0)
        {
            yield return input.Session.Freeze();
        }
    }

    private static ImportSession Collect(Stream stream, FrameSchema schema, CsvOptions? options, bool report)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(schema);
        var settings = (options ?? CsvOptions.Invariant).Validate(schema);
        var records = new CsvRecords(stream, settings);
        records.Read();
        var input = new CsvInput(records, schema, settings, report);
        while (records.Read())
        {
            input.Append(records);
        }

        return input.Session;
    }

    private static async Task<ImportSession> CollectAsync(Stream stream, FrameSchema schema, CsvOptions? options, bool report,
        CancellationToken cancellationToken)
    {
        var (records, input) = await OpenAsync(stream, schema, options, report, cancellationToken).ConfigureAwait(false);
        while (await records.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            input.Append(records, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return input.Session;
    }

    private static async ValueTask<(CsvRecords Records, CsvInput Input)> OpenAsync(Stream stream, FrameSchema schema,
        CsvOptions? options, bool report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(schema);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = (options ?? CsvOptions.Invariant).Validate(schema);
        var records = new CsvRecords(stream, settings);
        await records.ReadAsync(cancellationToken).ConfigureAwait(false);
        return (records, new CsvInput(records, schema, settings, report));
    }
}
