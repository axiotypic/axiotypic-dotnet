// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>Lines that are read from a stream that gives its bytes in pieces.</summary>
public sealed class LineReaderTests
{
    // Each of these can be split at any byte, such as inside a character or between a carriage return and a line feed.
    private static readonly string[] s_texts =
    [
        "", "\n", "\r", "\r\n", "\n\r", "\r\r\n\n", "one", "one\n", "one\r", "one\r\ntwo", "one\n\ntwo\r\rthree\r\n\r\nfour\n\r", "é漢😀\r\n漢\r😀é\n", "a\0b\u0085c\u2028d\n",
    ];

    public static TheoryData<string> Encodings => ["utf-8", "utf-16", "utf-16BE", "utf-32", "latin1", "iso-2022-jp"];

    [Theory]
    [MemberData(nameof(Encodings))]
    public async Task The_lines_are_those_of_a_stream_reader(string name)
    {
        var encoding = name is "iso-2022-jp" ? CodePagesEncodingProvider.Instance.GetEncoding(50220)! : Encoding.GetEncoding(name);
        foreach (var text in s_texts)
        {
            foreach (var bytes in (byte[][])[encoding.GetBytes(text), [.. encoding.GetPreamble(), .. encoding.GetBytes(text)], [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)]])
            {
                foreach (var size in (int[])[1, 2, 3, 5, int.MaxValue])
                {
                    Assert.Equal(await ReadWithStreamReaderAsync(bytes, size, encoding), await ReadAsync(bytes, size, encoding, int.MaxValue));
                }
            }
        }
    }

    // The lines end before, at and after each end of what is read at a time.
    [Fact]
    public async Task Long_lines_are_whole()
    {
        string[] lines = [.. Enumerable.Range(0, 50).Select(number => new string((char)('a' + (number % 26)), 4_050 + number)), new string('x', 3 * LineReader.ReadSize), "", new string('y', LineReader.ReadSize)];

        foreach (var end in (string[])["\n", "\r", "\r\n"])
        {
            Assert.Equal(lines, await ReadAsync(Encoding.UTF8.GetBytes(string.Join(end, lines)), int.MaxValue, Encoding.UTF8, 3 * LineReader.ReadSize));
        }
    }

    [Theory]
    [InlineData("12345", true)]
    [InlineData("12345\r\n12345\n", true)]
    [InlineData("123456", false)]
    [InlineData("123456\n", false)]
    [InlineData("漢漢漢漢漢\n", true)]
    [InlineData("漢漢漢漢漢漢\n", false)]
    public async Task The_limit_is_exact(string text, bool isRead)
    {
        foreach (var size in (int[])[1, 4, int.MaxValue])
        {
            var failure = await Record.ExceptionAsync(() => ReadAsync(Encoding.UTF8.GetBytes(text), size, Encoding.UTF8, 5));

            Assert.Equal(isRead ? null : typeof(InvalidDataException), failure?.GetType());
        }
    }

    // A stream reader waits for the next character, in case it is a line feed.
    [Theory]
    [InlineData("one\n")]
    [InlineData("one\r")]
    public async Task A_line_is_there_as_soon_as_it_has_ended(string text)
    {
        using var stream = new Pieces(Encoding.UTF8.GetBytes(text), int.MaxValue) { IsEndless = true };
        using var reader = new LineReader(stream, Encoding.UTF8, 5, () => new InvalidDataException());

        Assert.Equal("one", await reader.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().InTime());
    }

    // The stream gives as much as is read at a time, in fewer characters than bytes, and then no more.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_line_is_there_even_if_it_fills_a_read(bool startsWithPartOfMark)
    {
        // The mark takes three bytes, and the first read gets two of them. The second one then gets all of the rest.
        var line = startsWithPartOfMark ? new string('é', (LineReader.ReadSize / 2) - 2) + "xx" : new string('é', (LineReader.ReadSize / 2) - 1) + "x";
        byte[] bytes = [.. startsWithPartOfMark ? Encoding.UTF8.GetPreamble() : [], .. Encoding.UTF8.GetBytes(line + "\n")];
        using var stream = new Pieces(bytes, int.MaxValue) { IsEndless = true, FirstSize = startsWithPartOfMark ? 2 : int.MaxValue };
        using var reader = new LineReader(stream, Encoding.UTF8, int.MaxValue, () => new InvalidDataException());

        Assert.Equal(line, await reader.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().InTime());
    }

    [Fact]
    public async Task A_read_can_be_canceled()
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new Pieces([], 1) { IsEndless = true };
        using var reader = new LineReader(stream, Encoding.UTF8, 5, () => new InvalidDataException());
        var line = reader.ReadLineAsync(cancellation.Token).AsTask();

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => line.InTime());
    }

    private static async Task<List<string>> ReadAsync(byte[] bytes, int size, Encoding encoding, int maxLength)
    {
        using var stream = new Pieces(bytes, size);
        using var reader = new LineReader(stream, encoding, maxLength, () => new InvalidDataException());
        var lines = new List<string>();
        while (await reader.ReadLineAsync(TestContext.Current.CancellationToken) is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }

    private static async Task<List<string>> ReadWithStreamReaderAsync(byte[] bytes, int size, Encoding encoding)
    {
        using var stream = new Pieces(bytes, size);
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true);
        var lines = new List<string>();
        while (await reader.ReadLineAsync(TestContext.Current.CancellationToken) is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }

    /// <summary>Gives at most this many bytes at a time. An endless one then waits, as a program does that runs on.</summary>
    private sealed class Pieces(byte[] bytes, int size) : MemoryStream(bytes)
    {
        public bool IsEndless { get; init; }

        public int FirstSize { get; init; } = int.MaxValue;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (IsEndless && Position == Length)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, Position is 0 ? Math.Min(size, FirstSize) : size)], cancellationToken);
        }
    }
}
