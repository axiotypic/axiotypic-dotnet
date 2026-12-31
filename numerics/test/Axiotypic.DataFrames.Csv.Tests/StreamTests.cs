// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Csv;

public sealed class StreamTests
{
    [Fact]
    public async Task SingleByteReadsKeepUnicodeQuotedNewlinesEscapedQuotesAndTrailingEmpties()
    {
        var schema = FrameSchema.Create(Col.Named<string>("b"), Col.Named<string>("a"), Col.Named<string>("c"));
        const string csv = "\uFEFFa,b,c\r\n標本,\"A\r\nB,\"\"β\"\"🌿\",\r\n#keep,NA,\" \"";
        var token = TestContext.Current.CancellationToken;
        using var input = new Pipe(Encoding.UTF8.GetBytes(csv), token);
        var frame = await CsvFrames.ReadFrameAsync(input, schema, token);
        Assert.True(input.CanRead);
        Assert.Equal(["A\r\nB,\"β\"🌿", "NA"], frame.Column<string>("b").ToArray());
        Assert.Equal(["標本", "#keep"], frame.Column<string>("a").ToArray());
        Assert.Equal(["", " "], frame.Column<string>("c").ToArray());
        using var output = new Pipe([], token);
        await CsvFrames.WriteAsync(output, frame, schema, token);
        Assert.True(output.CanWrite);
        Assert.Equal("b,a,c\r\n\"A\r\nB,\"\"β\"\"🌿\",標本,\"\"\r\nNA,#keep,\" \"\r\n", output.Text);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(1000)]
    public void ARecordLongerThanSeveralBlocksKeepsEveryField(int length)
    {
        // Each record has 200 fields. The longest record has about 220,000 characters. A short record follows it.
        string[] names = [.. Enumerable.Range(0, 200).Select(i => $"c{i}")];
        string[] cells = [.. names.Select((_, i) => new string((char)('a' + (i % 26)), length + i))];
        string text = $"{string.Join(',', names)}\n{string.Join(',', cells)}\n{string.Join(',', names)}\n";
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var frame = CsvFrames.ReadFrame(input, FrameSchema.Create([.. names.Select(name => Col.Named<string>(name))]));
        for (int i = 0; i < names.Length; i++)
        {
            Assert.Equal([cells[i], names[i]], frame.Column<string>(names[i]).ToArray());
        }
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
        var error = Assert.Throws<InvalidDataException>(() => CsvFrames.ReadWithReport(stream, schema));
        Assert.DoesNotContain("broken", error.Message, StringComparison.Ordinal);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task BufferedInputReportsTheFirstErrorAndPreviewStopsAtTheSample()
    {
        var ct = TestContext.Current.CancellationToken;
        var schema = FrameSchema.Create(Col.Named<int>("n"));
        byte[] bytes = [.. "n\nbad\n"u8, 0xff];
        using var single = new Pipe(bytes, ct);
        var expected = await Assert.ThrowsAsync<FrameImportException>(() => CsvFrames.ReadFrameAsync(single, schema, ct));
        Assert.Equal(FrameImportReason.InvalidFormat, expected.Issue.Reason);
        using var input = new MemoryStream(bytes);
        var preview = CsvFrames.Preview(input, 1);
        Assert.Equal(1, preview.SampledRecords);
        Assert.Equal(typeof(string), preview.Columns[0].SuggestedType);
        input.Position = 0;
        var error = Assert.Throws<FrameImportException>(() => CsvFrames.ReadFrame(input, schema));
        Assert.Equal(expected.Issue.Reason, error.Issue.Reason);
        Assert.Equal(2, error.Issue.StartLine);
        input.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => CsvFrames.ReadWithReportAsync(input, schema, ct));
        input.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => CsvFrames.PreviewAsync(input, 2, ct));
    }

    [Fact]
    public async Task ByteLimitAppliesToConsumedRecordsBeforeCheckingForMoreData()
    {
        var ct = TestContext.Current.CancellationToken;
        var schema = FrameSchema.Create(Col.Named<int>("n"));
        var options = new CsvOptions { MaxBytes = 4 };
        using var input = new MemoryStream("n\nx\n2\n"u8.ToArray());
        var sample = await CsvFrames.PreviewAsync(input, 1, options, ct);
        Assert.Equal(1, sample.SampledRecords);
        Assert.Equal(4, input.Position);
        input.Position = 0;
        var error = await Assert.ThrowsAsync<FrameImportException>(() => CsvFrames.ReadFrameAsync(input, schema, options, ct));
        Assert.Equal(0, error.Issue.RecordIndex);
        input.Position = 0;
        Assert.Throws<InvalidDataException>(() => CsvFrames.ReadWithReport(input, schema, options));
    }

    [Fact]
    public async Task ACharacterSplitAtTheBlockBoundaryIsDecodedOnceAndCountedInBytes()
    {
        var ct = TestContext.Current.CancellationToken;
        var schema = FrameSchema.Create(Col.Named<string>("x"));
        string cell = new string('a', 8189) + "🌿";
        using var input = new MemoryStream(Encoding.UTF8.GetBytes($"x\n{cell}"));
        var options = new CsvOptions { MaxBytes = input.Length };
        var frame = await CsvFrames.ReadFrameAsync(input, schema, options, ct);
        Assert.Equal(cell, frame.Column<string>("x")[0]);
        input.Position = 0;
        var shortLimit = options with { MaxBytes = input.Length - 1 };
        Assert.Throws<InvalidDataException>(() => CsvFrames.ReadWithReport(input, schema, shortLimit));
    }

    [Fact]
    public void InvalidUtf8IncludingAnIncompleteLastCharacterIsFatal()
    {
        var schema = FrameSchema.Create(Col.Named<string>("x"));
        using var stream = new MemoryStream([120, 10, 0xe2, 0x82]);
        Assert.Throws<InvalidDataException>(() => CsvFrames.ReadWithReport(stream, schema));
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task CancellationBeforeAndDuringIOAndTransportFailuresNeverReturnAPrefix()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var schema = FrameSchema.Create(Col.Named<string>("x"));
        using var source = new Pipe("x\na\nb"u8.ToArray(), cts.Token) { OnRead = n => { if (n == 5) cts.Cancel(); } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CsvFrames.ReadWithReportAsync(source, schema, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CsvFrames.ReadFrameAsync(source, schema, cts.Token));
        Assert.True(source.CanRead);
        Assert.Equal(5, source.Reads);
        using var writerCts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var target = new Pipe([], writerCts.Token) { OnWrite = writerCts.Cancel };
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(["a"], "x"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CsvFrames.WriteAsync(target, frame, schema, writerCts.Token));
        Assert.True(target.CanWrite);

        var failure = new IOException();
        var token = TestContext.Current.CancellationToken;
        using var broken = new Pipe("x\na\nb"u8.ToArray(), token) { OnRead = n => { if (n == 5) throw failure; } };
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => CsvFrames.ReadWithReportAsync(broken, schema, token)));
        Assert.True(broken.CanRead);
    }

    [Fact]
    public async Task PreviewDescribesOnlyTheRequestedPrefixAndFlagsConflictsWithoutSeeking()
    {
        const string csv = "case,n,value,k,empty\n001,1,7,true,\n002,2.50,unknown,false,\n003,x,1,unknown,0";
        var ct = TestContext.Current.CancellationToken;
        var options = CsvOptions.Invariant.WithMissingTokens(Col.Named<double>("empty"), "");
        using var stream = new Pipe(Encoding.UTF8.GetBytes(csv), ct);
        var preview = await CsvFrames.PreviewAsync(stream, 2, options, ct);
        Assert.Equal(2, preview.SampledRecords);
        Assert.Equal(typeof(string), preview.Columns[0].SuggestedType);
        Assert.Equal(typeof(decimal), preview.Columns[1].SuggestedType);
        Assert.True(preview.Columns[2].HasConflicts);
        Assert.Equal(typeof(bool), preview.Columns[3].SuggestedType);
        Assert.Null(preview.Columns[4].SuggestedType);
        Assert.Equal(2, preview.Columns[4].MissingCount);
        Assert.True(stream.CanRead);
        using var all = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        Assert.True(CsvFrames.Preview(all, 3, options).Columns[1].HasConflicts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PreviewMatchesTokensByExactHeaderEvenAfterAConflict(bool withTokens)
    {
        using var stream = new MemoryStream("site,Site,site\n1,1,NA\nother,NA,3\nNA,NA,4"u8.ToArray());
        var options = withTokens
            ? CsvOptions.Invariant.WithMissingTokens(Col.Named<long>("site"), "NA")
            : CsvOptions.Invariant;

        var columns = CsvFrames.Preview(stream, 3, options).Columns;

        Assert.True(columns[0].HasConflicts);
        Assert.Equal(withTokens ? 1 : 0, columns[0].MissingCount);
        Assert.True(columns[1].HasConflicts);
        Assert.Equal(0, columns[1].MissingCount);
        Assert.Equal(withTokens ? typeof(long) : typeof(string), columns[2].SuggestedType);
        Assert.Equal(withTokens ? 1 : 0, columns[2].MissingCount);
    }

    [Theory]
    [InlineData("001", typeof(string))]
    [InlineData("-001", typeof(string))]
    [InlineData("+001", typeof(string))]
    [InlineData("\u2212001", typeof(string))]
    [InlineData("00.5", typeof(string))]
    [InlineData("-00.5", typeof(string))]
    [InlineData("-0", typeof(long))]
    [InlineData("+15", typeof(long))]
    [InlineData("-100", typeof(long))]
    [InlineData("-0.05", typeof(decimal))]
    [InlineData("1.001", typeof(decimal))]
    [InlineData("1e05", typeof(decimal))]
    public void PreviewKeepsACodeWithLeadingZerosAsText(string value, Type expected)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "\u2212";
        using var input = new MemoryStream(Encoding.UTF8.GetBytes($"code\n{value}\n"));
        var preview = CsvFrames.Preview(input, 1, new CsvOptions { Culture = culture });
        Assert.Equal(expected, preview.Columns[0].SuggestedType);
    }

    [Fact]
    public async Task WideRecordsAreWrittenInBlocksAndStopAtTheFirstCanceledWrite()
    {
        var ct = TestContext.Current.CancellationToken;
        const int width = 64;
        var schema = FrameSchema.Create(Enumerable.Range(0, width).Select(i => Col.Named<string>($"s{i}")).ToArray());
        string cell = new string('a', 4095) + "β";
        var frame = ReadOnlyDataFrame.Create(Enumerable.Range(0, width)
            .Select(i => (ReadOnlySeries)ReadOnlySeries.Create([cell], $"s{i}")).ToArray());
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var target = new Pipe([], cancel.Token) { OnWrite = cancel.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CsvFrames.WriteAsync(target, frame, schema, cancel.Token));
        Assert.InRange(target.Text.Length, 1, 32768);
        using var output = new MemoryStream();
        await CsvFrames.WriteAsync(output, frame, schema, ct);
        output.Position = 0;
        var copy = CsvFrames.ReadFrame(output, schema);
        for (int i = 0; i < width; i++)
        {
            Assert.Equal(cell, copy.Column<string>(i)[0]);
        }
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
        await CsvFrames.WriteAsync(stream, frame, schema, ct);
        Assert.True(stream.Length > 32768);
        stream.Position = 0;
        var sample = await CsvFrames.PreviewAsync(stream, 7, ct);
        Assert.Equal(7, sample.SampledRecords);
        stream.Position = 0;
        var copy = await CsvFrames.ReadFrameAsync(stream, schema, ct);
        Assert.Equal(values, copy.Column<string>("a,\"b").ToArray());
    }

    [Fact]
    public async Task BatchesKeepQuotedLinesAndReportGlobalPositionsOnANonSeekableStream()
    {
        var token = TestContext.Current.CancellationToken;
        const string csv = "label,id\r\n\"α\r\nβ\",1\r\ntwo,2\r\nthree,3\r\nfour,bad";
        using var input = new Pipe(Encoding.UTF8.GetBytes(csv), token);
        var schema = FrameSchema.Create(Col.Named<int>("id"), Col.Named<string>("label"));
        var batches = CsvFrames.ReadBatchesAsync(input, schema, 2, token);
        Assert.Equal(0, input.Reads);
        await using var iterator = batches.GetAsyncEnumerator(token);
        Assert.True(await iterator.MoveNextAsync());
        var first = iterator.Current;
        Assert.True(input.Reads < Encoding.UTF8.GetByteCount(csv));
        var failure = await Assert.ThrowsAsync<FrameImportException>(() => iterator.MoveNextAsync().AsTask());
        Assert.Equal(3, failure.Issue.RecordIndex);
        Assert.Equal(6, failure.Issue.StartLine);
        Assert.Equal("id", failure.Issue.Column);
        Assert.Equal(FrameImportReason.InvalidFormat, failure.Issue.Reason);
        Assert.True(input.CanRead);
        Assert.Equal([1, 2], first.Column<int>("id").ToArray());
        Assert.Equal(["α\r\nβ", "two"], first.Column<string>("label").ToArray());
    }

    [Fact]
    public async Task BatchLimitsIncludePreviousRecordsAndCancellationStopsEvenBufferedInput()
    {
        var token = TestContext.Current.CancellationToken;
        var schema = FrameSchema.Create(Col.Named<int>("id"));
        using var input = new MemoryStream("id\n1\n2\n3"u8.ToArray());
        var options = new CsvOptions { Limits = new() { MaxRows = 2 } };
        var batches = CsvFrames.ReadBatchesAsync(input, schema, 2, options, token);
        await using var iterator = batches.GetAsyncEnumerator(token);
        Assert.True(await iterator.MoveNextAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => iterator.MoveNextAsync().AsTask());
        input.Position = 0;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        await using var next = CsvFrames.ReadBatchesAsync(input, schema, 1, stop.Token).GetAsyncEnumerator(token);
        Assert.True(await next.MoveNextAsync());
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next.MoveNextAsync().AsTask());
        Assert.True(input.CanRead);
    }

    [Fact]
    public async Task BatchesRequireAHeaderButNeverYieldAnEmptyFrame()
    {
        var token = TestContext.Current.CancellationToken;
        var schema = FrameSchema.Create(Col.Named<int>("id"));
        using var input = new MemoryStream("id\n"u8.ToArray());
        Assert.Empty(await CsvFrames.ReadBatchesAsync(input, schema, 1, token).ToArrayAsync(token));
        using var empty = new MemoryStream();
        await Assert.ThrowsAsync<InvalidDataException>(() => CsvFrames.ReadBatchesAsync(empty, schema, 1, token).ToArrayAsync(token).AsTask());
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
