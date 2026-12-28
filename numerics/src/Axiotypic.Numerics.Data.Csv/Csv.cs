// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Data.Csv;

/// <summary>Reads and writes headered UTF-8 CSV. The caller owns the stream, even on failure.</summary>
public static partial class Csv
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
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(schema);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = (options ?? CsvOptions.Invariant).Validate(schema);
        var records = new CsvRecords(stream, settings);
        await records.ReadAsync(cancellationToken).ConfigureAwait(false);
        var input = new CsvInput(records, schema, settings, report);
        while (await records.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            input.Append(records, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return input.Session;
    }
}
