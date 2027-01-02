// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

public static partial class SpssFrames
{
    /// <summary>Writes a compressed .sav file in UTF-8. A failure of the stream can leave the start of a file.</summary>
    /// <remarks>
    /// <para>Every check comes before the first byte, so data that SPSS cannot hold leaves the stream as it was. If you read
    /// the file again, you get the same values, with these exceptions. A number of any type becomes a <see cref="double"/>,
    /// and true and false become 1 and 0. A missing text without a reason becomes an empty one. Times lose their
    /// <see cref="DateTime.Kind"/> and can round by up to 16 microseconds. The writer refuses the last 152 ticks of
    /// year 9999 because they round to year 10000.</para>
    /// <para>A reason in <see cref="SpssVariable.ReasonColumn"/> becomes its code again. A missing value without a reason
    /// becomes the system-missing value of SPSS, or spaces in a text.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">SPSS cannot hold a name, a label, a code or a value. The message names the column,
    /// and counts rows from 0.</exception>
    public static void Write(Stream stream, SpssDataset data)
    {
        ArgumentNullException.ThrowIfNull(stream);
        foreach (var block in new SavOutput(data).Blocks(CancellationToken.None))
        {
            stream.Write(block.Span);
        }
    }

    /// <summary>Writes a compressed .sav file in UTF-8. A failure of the stream, or a cancellation, can leave the start of a
    /// file.</summary>
    /// <remarks>See <see cref="Write"/> for what the file keeps.</remarks>
    /// <exception cref="ArgumentException">SPSS cannot hold a name, a label, a code or a value. The message names the column,
    /// and counts rows from 0.</exception>
    public static async Task WriteAsync(Stream stream, SpssDataset data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var block in new SavOutput(data).Blocks(cancellationToken))
        {
            await stream.WriteAsync(block, cancellationToken).ConfigureAwait(false);
        }
    }
}
