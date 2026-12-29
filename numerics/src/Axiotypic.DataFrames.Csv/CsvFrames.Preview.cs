// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Csv;

public static partial class CsvFrames
{
    /// <summary>Consumes a bounded sample to suggest types. The stream can advance beyond the sample due to buffering.</summary>
    public static CsvPreview Preview(Stream stream, int maxRecords, CsvOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var preview = new CsvSampler(maxRecords, options ?? CsvOptions.Invariant);
        var records = new CsvRecords(stream, preview.Options);
        records.Read();
        preview.Header(records);
        while (preview.NeedsRecord && records.Read())
        {
            preview.Add(records);
        }

        return preview.Result();
    }

    /// <summary>Consumes a bounded sample asynchronously with invariant defaults. Reopen or rewind before import.</summary>
    public static Task<CsvPreview> PreviewAsync(Stream stream, int maxRecords, CancellationToken cancellationToken) =>
        PreviewAsync(stream, maxRecords, null, cancellationToken);

    /// <summary>Consumes a bounded sample asynchronously. Reopen or rewind the stream before importing it.</summary>
    public static async Task<CsvPreview> PreviewAsync(Stream stream, int maxRecords, CsvOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        var preview = new CsvSampler(maxRecords, options ?? CsvOptions.Invariant);
        var records = new CsvRecords(stream, preview.Options);
        await records.ReadAsync(cancellationToken).ConfigureAwait(false);
        preview.Header(records);
        while (preview.NeedsRecord && await records.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            preview.Add(records);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return preview.Result();
    }
}
