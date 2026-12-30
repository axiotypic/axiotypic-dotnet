// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.DataFrames.Import;

/// <summary>Reads files whose fields have fixed positions. The caller owns the stream, even on failure.</summary>
/// <remarks>
/// <para>The files are ASCII or UTF-8. Numbers use a point and no separators for thousands. Dates and times use ISO formats.
/// For another format, such as 20240229, read the field as text and convert it with
/// <see cref="ImportField{TSource, T}.ConvertFrom{TInput}(Func{TInput, T})"/>.</para>
/// <para>A field of spaces is an error for a number, unless an empty text is one of its missing texts. A letter in a number,
/// text that is not valid UTF-8 and a record of the wrong length are errors too. <see cref="FrameImportIssue"/> gives the
/// record, the field and the position. Input beyond the record limit throws <see cref="InvalidOperationException"/>, and a
/// layout without fields throws <see cref="ArgumentException"/>. None of these returns an unfinished frame.</para>
/// </remarks>
public static class FixedWidthFrames
{
    /// <summary>Reads one frame, stopping at the first invalid field or record.</summary>
    /// <exception cref="FrameImportException">A record contains an invalid field or has the wrong length.</exception>
    public static ReadOnlyDataFrame ReadFrame(Stream stream, FixedWidthLayout layout, FrameImportOptions? options = null) =>
        Collect(stream, layout, options, report: false).Freeze();

    /// <summary>Skips invalid records and reports their errors in input order.</summary>
    /// <exception cref="FrameImportException">The layout has no line endings, but a record holds one. The places of the
    /// records after it are unknown.</exception>
    public static FrameImportResult ReadWithReport(Stream stream, FixedWidthLayout layout, FrameImportOptions? options = null) =>
        Collect(stream, layout, options, report: true).Report();

    /// <summary>Reads one frame asynchronously with the default limits.</summary>
    /// <inheritdoc cref="ReadFrameAsync(Stream, FixedWidthLayout, FrameImportOptions, CancellationToken)"/>
    public static Task<ReadOnlyDataFrame> ReadFrameAsync(Stream stream, FixedWidthLayout layout, CancellationToken cancellationToken) =>
        ReadFrameAsync(stream, layout, null, cancellationToken);

    /// <summary>Reads one frame asynchronously, stopping at the first invalid field or record.</summary>
    /// <exception cref="FrameImportException">A record contains an invalid field or has the wrong length.</exception>
    public static async Task<ReadOnlyDataFrame> ReadFrameAsync(Stream stream, FixedWidthLayout layout, FrameImportOptions? options,
        CancellationToken cancellationToken) =>
        (await CollectAsync(stream, layout, options, report: false, cancellationToken).ConfigureAwait(false)).Freeze();

    /// <summary>Skips invalid records asynchronously and reports their errors, with the default limits.</summary>
    /// <inheritdoc cref="ReadWithReportAsync(Stream, FixedWidthLayout, FrameImportOptions, CancellationToken)"/>
    public static Task<FrameImportResult> ReadWithReportAsync(Stream stream, FixedWidthLayout layout, CancellationToken cancellationToken) =>
        ReadWithReportAsync(stream, layout, null, cancellationToken);

    /// <summary>Skips invalid records asynchronously and reports their errors in input order. Cancellation returns no partial
    /// result.</summary>
    /// <exception cref="FrameImportException">The layout has no line endings, but a record holds one. The places of the
    /// records after it are unknown.</exception>
    public static async Task<FrameImportResult> ReadWithReportAsync(Stream stream, FixedWidthLayout layout, FrameImportOptions? options,
        CancellationToken cancellationToken) =>
        (await CollectAsync(stream, layout, options, report: true, cancellationToken).ConfigureAwait(false)).Report();

    /// <summary>Reads owned frames of up to <paramref name="batchSize"/> rows with the default limits.</summary>
    /// <inheritdoc cref="ReadBatchesAsync(Stream, FixedWidthLayout, int, FrameImportOptions, CancellationToken)"/>
    public static IAsyncEnumerable<ReadOnlyDataFrame> ReadBatchesAsync(Stream stream, FixedWidthLayout layout, int batchSize,
        CancellationToken cancellationToken) =>
        ReadBatchesAsync(stream, layout, batchSize, null, cancellationToken);

    /// <summary>Reads owned, nonempty frames of up to <paramref name="batchSize"/> rows in file order.</summary>
    /// <remarks>The reader holds one batch and a small buffer, however long the file is. Limits, record indices and line
    /// numbers span all batches. Failure or cancellation discards the unfinished batch. Earlier frames stay valid. The stream
    /// stays open, but the reader may have taken bytes past the last record that it returned.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The batch size is outside [1, Array.MaxLength].</exception>
    /// <exception cref="FrameImportException">A record contains an invalid field or has the wrong length.</exception>
    public static async IAsyncEnumerable<ReadOnlyDataFrame> ReadBatchesAsync(Stream stream, FixedWidthLayout layout, int batchSize,
        FrameImportOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ImportSession.ValidateBatchSize(batchSize);
        var (records, input) = Open(stream, layout, options, report: false);
        while (await records.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            input.Append(records, cancellationToken);
            if (input.Session.Count == batchSize)
            {
                yield return input.Session.Freeze();
            }
        }

        if (input.Session.Count > 0)
        {
            yield return input.Session.Freeze();
        }
    }

    private static ImportSession Collect(Stream stream, FixedWidthLayout layout, FrameImportOptions? options, bool report)
    {
        var (records, input) = Open(stream, layout, options, report);
        while (records.Read())
        {
            input.Append(records);
        }

        return input.Session;
    }

    private static async Task<ImportSession> CollectAsync(Stream stream, FixedWidthLayout layout, FrameImportOptions? options,
        bool report, CancellationToken cancellationToken)
    {
        var (records, input) = Open(stream, layout, options, report);
        while (await records.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            input.Append(records, cancellationToken);
        }

        return input.Session;
    }

    private static (FixedWidthRecords Records, FixedWidthInput Input) Open(Stream stream, FixedWidthLayout layout,
        FrameImportOptions? options, bool report)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(layout);
        return (new(stream, layout), new(layout, options ?? FrameImportOptions.Default, report));
    }
}
