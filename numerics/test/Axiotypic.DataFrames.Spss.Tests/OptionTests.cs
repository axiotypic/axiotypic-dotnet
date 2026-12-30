// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Spss.Tests;

public class OptionTests
{
    [Fact]
    public void ReadsTheEncodingThatTheFileNames()
    {
        // Cyrillic "Да" in windows-1251, and Japanese "はい" in Shift JIS.
        Assert.Equal("Да", First([0xC4, 0xE0], file => file.CharacterCode(1251)));
        Assert.Equal("Да", First([0xC4, 0xE0], file => file.CharacterCode(1252).Extension(20, "windows-1251")));
        Assert.Equal("はい", First([0x82, 0xCD, 0x82, 0xA2], file => file.CharacterCode(932)));
        Assert.Equal("é", First([0xC3, 0xA9], file => file.Extension(20, "UTF-8")));
        Assert.Equal("Да", First([0xC4, 0xE0], file => file.Extension(20, "UTF-8"), CodePagesEncodingProvider.Instance.GetEncoding(1251)));
    }

    // Older versions of SPSS wrote the code for ASCII whatever they used.
    [Theory]
    [InlineData(2)]
    [InlineData(65001)]
    public void NamesTheCellAndTheOptionWhenATextDoesNotFit(int code)
    {
        var error = Assert.Throws<InvalidDataException>(() => First([0xE9], file => file.CharacterCode(code)));
        Assert.Contains("Row 0, column 'T'", error.Message, StringComparison.Ordinal);
        Assert.Contains("SpssOptions.Encoding", error.Message, StringComparison.Ordinal);
        Assert.Equal("é", First([0xE9], file => file.CharacterCode(code), Encoding.Latin1));
    }

    // A program that cuts a text to fit its field can cut a letter in half. Elsewhere, half a letter can mean that the file
    // names the wrong encoding: "café" in windows-1252 ends with what looks like the start of a letter in UTF-8.
    [Fact]
    public void LeavesOutHalfALetterOnlyAtTheEndOfAFullField()
    {
        Assert.Equal("abcdefg", First([.. "abcdefg"u8, 0xC3], file => file.CharacterCode(65001)));
        Assert.Equal("abcdef", First([.. "abcdef "u8, 0xC3], file => file.CharacterCode(65001)));
        Assert.Equal("はいは", First([0x82, 0xCD, 0x82, 0xA2, 0x82, 0xCD, (byte)' ', 0x82], file => file.CharacterCode(932)));
        Assert.Throws<InvalidDataException>(() => First([.. "abc"u8, 0xC3], file => file.CharacterCode(65001)));
        Assert.Throws<InvalidDataException>(() => First([.. "abc"u8, 0xC3, .. "efgh"u8], file => file.CharacterCode(65001)));
        Assert.Throws<InvalidDataException>(() => First([0xE9, .. "bcdefg"u8, 0xC3], file => file.CharacterCode(65001)));
    }

    // A label has no fixed length, so half a letter at its end means that the file names the wrong encoding. The exceptions are
    // the lengths at which programs cut a label.
    [Theory]
    [InlineData(4, false)]
    [InlineData(119, false)]
    [InlineData(120, true)]
    [InlineData(254, false)]
    [InlineData(255, true)]
    [InlineData(256, true)]
    public void LeavesOutHalfALetterOfALabelOnlyWhereProgramsCutIt(int length, bool mayBeCut)
    {
        string start = new('a', length - 1);
        var file = new SavBuilder { Rows = 0 }.Variable("N", label: start + "é").CharacterCode(65001).EndOfDictionary();
        if (mayBeCut)
        {
            Assert.Equal(start, file.Read().Variable("N").Label);
        }
        else
        {
            var error = Assert.Throws<InvalidDataException>(() => file.Read());
            Assert.Contains("The label of 'N'", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(start + "é", file.Read(new() { Encoding = Encoding.Latin1 }).Variable("N").Label);
    }

    // .NET knows these encodings, but not under these names. PSPP's manual lists the first six as names and codes that people
    // have seen in files.
    [Theory]
    [InlineData("cp932", 932, "はい", 0x82, 0xCD, 0x82, 0xA2)]
    [InlineData("windows-31j", 932, "はい", 0x82, 0xCD, 0x82, 0xA2)]
    [InlineData("CP950", 2, "你", 0xA7, 0x41)]
    [InlineData("cp28605", 2, "€", 0xA4)]
    [InlineData("cp874", 9066, "ก", 0xA1)]
    [InlineData("cp1253", 1253, "α", 0xE1)]
    [InlineData("windows-936", 1252, "你", 0xC4, 0xE3)]
    [InlineData("UTF8", 1252, "é", 0xC3, 0xA9)]
    public void KnowsTheNamesThatSpssGivesToEncodings(string name, int code, string expected, params int[] bytes)
    {
        byte[] text = [.. bytes.Select(value => (byte)value)];
        Assert.Equal(expected, First(text, file => file.CharacterCode(code).Extension(20, name)));
        Assert.Equal(expected, First(text, file => file.Extension(20, name)));
        Assert.Equal("A", First([65], file => file.CharacterCode(code).Extension(20, name), Encoding.Latin1));
    }

    // The bytes are "가" in code page 949.
    [Fact]
    public void UsesTheCodeIfTheNameOfTheEncodingIsNotKnown()
    {
        Assert.Equal("가", First([0xB0, 0xA1], file => file.CharacterCode(949).Extension(20, "x-windows-949")));
        var error = Assert.Throws<InvalidDataException>(() =>
            First([65], file => file.CharacterCode(2).Extension(20, "no-such-encoding")));
        Assert.Contains("no-such-encoding", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => First([65], file => file.CharacterCode(936).Extension(20, "utf-16")));
    }

    [Fact]
    public void RefusesAnEncodingThatItCannotUse()
    {
        var unknown = Assert.Throws<InvalidDataException>(() => First([65], file => file.Extension(20, "no-such-encoding")));
        Assert.Contains("no-such-encoding", unknown.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => First([65], file => file.CharacterCode(1)));
        Assert.Throws<InvalidDataException>(() => First([65], file => file.Extension(20, "utf-16")));
        Assert.Throws<InvalidDataException>(() => First([65], file => file.Extension(20, "cp0")));
        Assert.Throws<InvalidDataException>(() => First([65], file => file.Extension(20, "cp037")));
        Assert.Throws<ArgumentException>(() => First([65], file => file, Encoding.Unicode));
        Assert.Equal("A", First([65], file => file.Extension(20, "no-such-encoding"), Encoding.UTF8));
    }

    [Fact]
    public void RefusesFilesOfOtherKindsAndSaysWhatToDo()
    {
        var zsav = new SavBuilder { Mark = "$FL3", Compression = 2, Rows = 0 }.Variable("N").EndOfDictionary();
        Assert.Contains("Save it as .sav", Assert.Throws<NotSupportedException>(() => zsav.Read()).Message, StringComparison.Ordinal);
        var encrypted = new byte[64];
        "ENCRYPTEDSAV"u8.CopyTo(encrypted.AsSpan(8));
        Assert.Contains("password", Assert.Throws<NotSupportedException>(() => Sav.Read(encrypted)).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => Sav.Read("name,age\nAnn,31\n"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => new SavBuilder { Compression = 2, Rows = 0 }.Variable("N").EndOfDictionary().Read());
    }

    [Fact]
    public void StopsAtEachLimit()
    {
        var bytes = Sav.Fixture("survey.sav");
        Assert.Equal(7, Sav.Read(bytes, new() { Limits = new() { MaxRows = 7, MaxColumns = 6 }, MaxBytes = bytes.Length }).Frame.RowCount);
        Assert.Throws<InvalidOperationException>(() => Sav.Read(bytes, new() { Limits = new() { MaxRows = 6 } }));
        Assert.Throws<InvalidDataException>(() => Sav.Read(bytes, new() { Limits = new() { MaxColumns = 5 } }));
        Assert.Throws<InvalidDataException>(() => Sav.Read(bytes, new() { MaxBytes = bytes.Length - 1 }));
        var error = Assert.Throws<FrameImportException>(() => Sav.Read(bytes, new() { Limits = new() { MaxFieldLength = 2 } }));
        Assert.Equal((0, "respondent", FrameImportReason.FieldTooLong), (error.Issue.RecordIndex, error.Issue.Column, error.Issue.Reason));
    }

    // A text in several parts is one column, so 1,003 bytes in 4 parts must not count as 4.
    [Fact]
    public void CountsALongTextAsOneColumn() =>
        Assert.Equal(6, Sav.Read(Sav.Fixture("texts.sav"), new() { Limits = new() { MaxColumns = 6 } }).Frame.ColumnCount);

    // 32,767 bytes are the longest text of SPSS, and take 131 parts.
    [Fact]
    public void ReadsTheLongestTextAsOneColumn()
    {
        var file = new SavBuilder { Rows = 0 };
        for (int part = 0; part < 130; part++)
        {
            _ = file.Variable($"T{part}", 255);
        }

        _ = file.Variable("T130", 32_767 - (130 * 252)).Extension(14, "T0=32767").EndOfDictionary();
        Assert.Equal("A32767", Assert.Single(file.Read(new() { Limits = new() { MaxColumns = 1 } }).Variables).Format);
    }

    // The stream cannot say how long it is, so only the limit can stop the reader.
    [Theory]
    [InlineData(100)]
    [InlineData(5_000)]
    [InlineData(1_048_832)]
    public async Task ReadsAtMostOneByteMoreThanTheLimit(int maxBytes)
    {
        var options = new SpssOptions { MaxBytes = maxBytes };
        using var first = new Upload(null);
        Assert.Throws<InvalidDataException>(() => SpssFrames.Read(first, options));
        Assert.Equal(maxBytes + 1, first.Taken);
        using var second = new Upload(null);
        await Assert.ThrowsAsync<InvalidDataException>(() => SpssFrames.ReadAsync(second, options, CancellationToken.None));
        Assert.Equal(maxBytes + 1, second.Taken);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100_000)]
    public async Task ReadsAStreamOfExactlyTheLimit(int rows)
    {
        byte[] bytes = new SavBuilder { Rows = rows }.Variable("N").EndOfDictionary().Double(new double[rows]).ToArray();
        using var exact = new Upload(bytes);
        var data = await SpssFrames.ReadAsync(exact, new() { MaxBytes = bytes.Length }, CancellationToken.None);
        Assert.Equal(rows, data.Frame.RowCount);
        using var unlimited = new Upload(bytes);
        Assert.Equal(rows, SpssFrames.Read(unlimited, new() { MaxBytes = long.MaxValue }).Frame.RowCount);
        using var tooLong = new Upload(bytes);
        Assert.Throws<InvalidDataException>(() => SpssFrames.Read(tooLong, new() { MaxBytes = bytes.Length - 1 }));
    }

    [Fact]
    public async Task StopsAfterTheCurrentReadEvenWhenTheStreamIgnoresCancellation()
    {
        using var source = new CancellationTokenSource();
        using var stream = new CancelingStream(source);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SpssFrames.ReadAsync(stream, source.Token));
        Assert.Equal(1, stream.Position);
    }

    private sealed class CancelingStream(CancellationTokenSource source) : MemoryStream(Sav.Fixture("survey.sav"))
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await source.CancelAsync().ConfigureAwait(false);
            return await base.ReadAsync(buffer[..1], CancellationToken.None).ConfigureAwait(false);
        }
    }

    [Fact]
    public async Task ChecksTheArgumentsAndTheToken()
    {
        using var stream = new MemoryStream(Sav.Fixture("survey.sav"));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SpssFrames.ReadAsync(stream, source.Token));
        Assert.Equal(0, stream.Position);
        Assert.Throws<ArgumentNullException>(() => SpssFrames.Read(null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => SpssFrames.ReadAsync(null!, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => SpssFrames.Read(stream, new() { Limits = null! }));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpssFrames.Read(stream, new() { MaxBytes = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpssFrames.Read(stream, new() { Limits = new() { MaxColumns = 0 } }));
    }

    // Cannot seek. Gives zeros without end if there are no bytes.
    private sealed class Upload(byte[]? bytes) : Stream
    {
        internal int Taken { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int length = bytes is null ? count : Math.Min(count, bytes.Length - Taken);
            bytes?.AsSpan(Taken, length).CopyTo(buffer.AsSpan(offset));
            Taken += length;
            return length;
        }

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // Reads a file with one text of up to 8 bytes. The caller adds what the file says about its encoding.
    private static string First(byte[] text, Func<SavBuilder, SavBuilder> describe, Encoding? encoding = null)
    {
        var file = describe(new SavBuilder { Rows = 1 }.Variable("T", 8)).EndOfDictionary().Bytes(text).Text("", 8 - text.Length);
        return file.Read(new() { Encoding = encoding }).Frame.Column(Col.Named<string>("T"))[0];
    }
}
