// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Spss;

/// <summary>Reads SPSS data files (.sav) into data frames, and writes them. The caller owns the stream, even on failure.</summary>
/// <remarks>
/// <para>A number becomes a <see cref="double"/>, with NaN for a gap. A text becomes a <see cref="string"/> without the
/// spaces at its end. A date, month, quarter or week becomes an <see cref="NaValue{T}"/> of <see cref="DateOnly"/>, and a
/// date with a time an <see cref="NaValue{T}"/> of <see cref="DateTime"/>. A time of day or a length of time stays a
/// number of seconds.</para>
/// <para>A code that the file declares as missing, such as 99 for "Refused", becomes a missing value, and a second column
/// gives the reason. <see cref="SpssOptions.MissingCodeHandling"/> changes this. A text column that declares such codes becomes an
/// <see cref="NaValue{T}"/> of <see cref="string"/>, unless the codes are kept. The columns also have the labels of their
/// values.</para>
/// <para>A damaged or shortened file, a text that does not fit its encoding, and a file beyond the column or byte limit
/// throw <see cref="InvalidDataException"/>. A value that does not fit the type of its column, and a text beyond the length
/// limit, throw <see cref="FrameImportException"/>. A file beyond the row limit throws
/// <see cref="InvalidOperationException"/>. A .zsav or encrypted file throws <see cref="NotSupportedException"/>. None of
/// these returns an unfinished frame.</para>
/// </remarks>
public static partial class SpssFrames
{
    /// <summary>Reads the rest of the stream as one file.</summary>
    /// <exception cref="ArgumentException">A column of reasons would have the name of a variable. Change
    /// <see cref="SpssOptions.ReasonSuffix"/>.</exception>
    public static SpssDataset Read(Stream stream, SpssOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var settings = (options ?? SpssOptions.Default).Validate();
        var buffer = new SavBuffer(stream, settings.MaxBytes);
        while (buffer.Add(stream.Read(buffer.Free.Span)))
        {
        }

        return SavFile.Read(buffer.Written, settings, CancellationToken.None);
    }

    /// <summary>Reads the rest of the stream as one file with the default options.</summary>
    /// <exception cref="ArgumentException">A column of reasons would have the name of a variable. Use options with another
    /// <see cref="SpssOptions.ReasonSuffix"/>.</exception>
    public static Task<SpssDataset> ReadAsync(Stream stream, CancellationToken cancellationToken) =>
        ReadAsync(stream, null, cancellationToken);

    /// <summary>Reads the rest of the stream as one file.</summary>
    /// <exception cref="ArgumentException">A column of reasons would have the name of a variable. Change
    /// <see cref="SpssOptions.ReasonSuffix"/>.</exception>
    public static async Task<SpssDataset> ReadAsync(Stream stream, SpssOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = (options ?? SpssOptions.Default).Validate();
        var buffer = new SavBuffer(stream, settings.MaxBytes);
        while (buffer.Add(await stream.ReadAsync(buffer.Free, cancellationToken).ConfigureAwait(false)))
        {
            // A stream may return data even after cancellation.
            cancellationToken.ThrowIfCancellationRequested();
        }

        return SavFile.Read(buffer.Written, settings, cancellationToken);
    }
}
