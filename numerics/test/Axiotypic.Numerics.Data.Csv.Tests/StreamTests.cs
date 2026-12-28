// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Numerics.Data.Csv;

public sealed class StreamTests
{
    [Fact]
    public async Task SingleByteReadsKeepUnicodeQuotedNewlinesEscapedQuotesAndTrailingEmpties()
    {
        var schema = FrameSchema.Create(Col.Named<string>("b"), Col.Named<string>("a"), Col.Named<string>("c"));
        const string csv = "\uFEFFa,b,c\r\n標本,\"A\r\nB,\"\"β\"\"🌿\",\r\n#keep,NA,\" \"";
        var token = TestContext.Current.CancellationToken;
        using var input = new Pipe(Encoding.UTF8.GetBytes(csv), token);
        var frame = await Csv.ReadFrameAsync(input, schema, token);
        Assert.True(input.CanRead);
        Assert.Equal(["A\r\nB,\"β\"🌿", "NA"], frame.Column<string>("b").ToArray());
        Assert.Equal(["標本", "#keep"], frame.Column<string>("a").ToArray());
        Assert.Equal(["", " "], frame.Column<string>("c").ToArray());
        using var output = new Pipe([], token);
        await Csv.WriteAsync(output, frame, schema, token);
        Assert.True(output.CanWrite);
        Assert.Equal("b,a,c\r\n\"A\r\nB,\"\"β\"\"🌿\",標本,\"\"\r\nNA,#keep,\" \"\r\n", output.Text);
    }

    [Theory]
    [InlineData("x\ngood\n\"broken")]
    [InlineData("x\nabc\"def")]
    [InlineData("x\n\"ok\"oops")]
    [InlineData("x\n\"\"\"")]
    [InlineData("\"broken")]
    [InlineData("")]
    public void BrokenInputAbortsEvenAfterAcceptedRecords(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var schema = FrameSchema.Create(Col.Named<string>("x"));
        var error = Assert.Throws<InvalidDataException>(() => Csv.ReadWithReport(stream, schema));
        Assert.DoesNotContain("broken", error.Message, StringComparison.Ordinal);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void InvalidUtf8IncludingAnIncompleteLastCharacterIsFatal()
    {
        var schema = FrameSchema.Create(Col.Named<string>("x"));
        using var stream = new MemoryStream([120, 10, 0xe2, 0x82]);
        Assert.Throws<InvalidDataException>(() => Csv.ReadWithReport(stream, schema));
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task CancellationBeforeAndDuringIOAndTransportFailuresNeverReturnAPrefix()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var schema = FrameSchema.Create(Col.Named<string>("x"));
        using var source = new Pipe("x\na\nb"u8.ToArray(), cts.Token) { OnRead = n => { if (n == 5) cts.Cancel(); } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Csv.ReadWithReportAsync(source, schema, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Csv.ReadFrameAsync(source, schema, cts.Token));
        Assert.True(source.CanRead);
        Assert.Equal(5, source.Reads);
        using var writerCts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var target = new Pipe([], writerCts.Token) { OnWrite = writerCts.Cancel };
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(["a"], "x"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Csv.WriteAsync(target, frame, schema, writerCts.Token));
        Assert.True(target.CanWrite);

        var failure = new IOException();
        var token = TestContext.Current.CancellationToken;
        using var broken = new Pipe("x\na\nb"u8.ToArray(), token) { OnRead = n => { if (n == 5) throw failure; } };
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => Csv.ReadWithReportAsync(broken, schema, token)));
        Assert.True(broken.CanRead);
    }

    [Fact]
    public async Task PreviewDescribesOnlyTheRequestedPrefixAndFlagsConflictsWithoutSeeking()
    {
        const string csv = "case,n,value,k,empty\n001,1,7,true,\n002,2.50,unknown,false,\n003,x,1,unknown,0";
        var ct = TestContext.Current.CancellationToken;
        var options = CsvOptions.Invariant.WithMissingTokens(Col.Named<double>("empty"), "");
        using var stream = new Pipe(Encoding.UTF8.GetBytes(csv), ct);
        var preview = await Csv.PreviewAsync(stream, 2, options, ct);
        Assert.Equal(2, preview.SampledRecords);
        Assert.Equal(typeof(string), preview.Columns[0].SuggestedType);
        Assert.Equal(typeof(decimal), preview.Columns[1].SuggestedType);
        Assert.True(preview.Columns[2].HasConflicts);
        Assert.Equal(typeof(bool), preview.Columns[3].SuggestedType);
        Assert.Null(preview.Columns[4].SuggestedType);
        Assert.Equal(2, preview.Columns[4].MissingCount);
        Assert.True(stream.CanRead);
        using var all = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        Assert.True(Csv.Preview(all, 3, options).Columns[1].HasConflicts);
    }

    [Fact]
    public async Task ArbitraryTextRoundTripsAcrossManyReadAndWriteBlocks()
    {
        string[] parts = ["", "\0", " ", "abc", "#", "β", "\uFEFF", "🌿", "\r", "\n", "\r\n", "\"", ",", "\"\""];
        var values = (from first in parts
                      from second in parts
                      from third in parts
                      select first + second + third + second + first).ToArray();
        var schema = FrameSchema.Create(Col.Named<string>("a,\"b"));
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "a,\"b"));
        using var stream = new MemoryStream();
        var ct = TestContext.Current.CancellationToken;
        await Csv.WriteAsync(stream, frame, schema, ct);
        Assert.True(stream.Length > 32768);
        stream.Position = 0;
        var sample = await Csv.PreviewAsync(stream, 7, ct);
        Assert.Equal(7, sample.SampledRecords);
        stream.Position = 0;
        var copy = await Csv.ReadFrameAsync(stream, schema, ct);
        Assert.Equal(values, copy.Column<string>("a,\"b").ToArray());
    }

    private sealed class Pipe(byte[] source, CancellationToken expected) : Stream
    {
        private readonly MemoryStream _output = new();
        private int _index;
        private bool _closed;

        internal Action<int>? OnRead { get; init; }
        internal Action? OnWrite { get; init; }
        internal int Reads { get; private set; }
        internal string Text => Encoding.UTF8.GetString(_output.ToArray());

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Assert.Equal(expected, cancellationToken);
            Reads++;
            OnRead?.Invoke(Reads);
            if (_index == source.Length)
            {
                return ValueTask.FromResult(0);
            }

            buffer.Span[0] = source[_index++];
            return ValueTask.FromResult(1);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Assert.Equal(expected, cancellationToken);
            OnWrite?.Invoke();
            _output.Write(buffer.Span);
            return ValueTask.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closed = true;
                _output.Dispose();
            }

            base.Dispose(disposing);
        }

        public override bool CanRead => !_closed;
        public override bool CanWrite => !_closed;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
