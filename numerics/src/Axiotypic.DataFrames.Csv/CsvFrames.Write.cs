// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Csv;

public static partial class CsvFrames
{
    /// <summary>Writes the schema columns in order, including a header and CRLF line endings. A failure may leave a prefix.</summary>
    public static void Write(Stream stream, IReadOnlyDataFrame frame, FrameSchema schema, CsvOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var output = new CsvOutput(frame, schema, options ?? CsvOptions.Invariant);
        while (output.NextBlock())
        {
            stream.Write(output.Bytes.Span);
        }
    }

    /// <summary>Writes UTF-8 CSV asynchronously with the invariant defaults.</summary>
    public static Task WriteAsync(Stream stream, IReadOnlyDataFrame frame, FrameSchema schema, CancellationToken cancellationToken) =>
        WriteAsync(stream, frame, schema, null, cancellationToken);

    /// <summary>Writes the header and selected columns asynchronously. Cancellation or failure may leave a prefix.</summary>
    public static async Task WriteAsync(Stream stream, IReadOnlyDataFrame frame, FrameSchema schema, CsvOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        var output = new CsvOutput(frame, schema, options ?? CsvOptions.Invariant);
        while (output.NextBlock(cancellationToken))
        {
            await stream.WriteAsync(output.Bytes, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
