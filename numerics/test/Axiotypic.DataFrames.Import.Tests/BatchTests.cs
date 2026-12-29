// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using System.Runtime.CompilerServices;

namespace Axiotypic.DataFrames.Import;

public sealed class BatchTests
{
    private static ColumnRef<int> Id => Col.Named<int>("id");

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 4)]
    [InlineData(6, 3)]
    [InlineData(17, 5)]
    [InlineData(4, 1)]
    [InlineData(3, 1_000_000_000)]
    public async Task EveryRecordAppearsOnceAndRetainedBatchesKeepTheirValues(int count, int batchSize)
    {
        var token = TestContext.Current.CancellationToken;
        int calls = 0;
        var mapping = FrameRows.For<int>().Column(Id, i => { calls++; return i; });
        var source = Enumerable.Range(1, count).ToAsyncEnumerable();
        var frames = await mapping.ReadBatchesAsync(source, batchSize, token).ToArrayAsync(token);
        Assert.Equal(count, calls);
        Assert.Equal((count + batchSize - 1) / batchSize, frames.Length);
        for (int i = 0; i < frames.Length; i++)
        {
            int start = i * batchSize;
            int length = Math.Min(count - start, batchSize);
            Assert.Equal(Enumerable.Range(start + 1, length), frames[i].Column(Id).ToArray());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StoppingBetweenBatchesDisposesTheSourceWithoutRequestingAnotherRow(bool cancel)
    {
        var token = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        bool disposed = false;
        async IAsyncEnumerable<int> Source([EnumeratorCancellation] CancellationToken ct = default)
        {
            try
            {
                await Task.Yield();
                yield return 1;
                throw new InvalidOperationException("Read past the requested batch.");
            }
            finally
            {
                disposed = true;
                Assert.Equal(cancel, ct.IsCancellationRequested);
            }
        }

        var mapping = FrameRows.For<int>().Column(Id, i => i);
        var batches = mapping.ReadBatchesAsync(Source(token), 1, token);
        Assert.False(disposed);
        await using (var iterator = batches.GetAsyncEnumerator(stop.Token))
        {
            Assert.True(await iterator.MoveNextAsync());
            Assert.Equal(1, iterator.Current.Column(Id)[0]);
            if (cancel)
            {
                await stop.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => iterator.MoveNextAsync().AsTask());
            }
        }

        Assert.True(disposed);
    }

    [Fact]
    public async Task AFailedRecordDiscardsOnlyTheUnfinishedBatchAndKeepsItsInputIndex()
    {
        var token = TestContext.Current.CancellationToken;
        var mapping = FrameRows.For<string>().Column(Col.Named<string>("code"), s => s);
        var options = new FrameImportOptions { Source = "visits", MaxFieldLength = 1 };
        string[] records = ["a", "b", "c", "long"];
        var batches = mapping.ReadBatchesAsync(records.ToAsyncEnumerable(), 2, options, token);
        await using var iterator = batches.GetAsyncEnumerator(token);
        Assert.True(await iterator.MoveNextAsync());
        var first = iterator.Current;
        var failure = await Assert.ThrowsAsync<FrameImportException>(() => iterator.MoveNextAsync().AsTask());
        Assert.Equal("visits", failure.Issue.Source);
        Assert.Equal(3, failure.Issue.RecordIndex);
        Assert.Equal(FrameImportReason.FieldTooLong, failure.Issue.Reason);
        Assert.Equal(["a", "b"], first.Column<string>("code").ToArray());
    }

    [Fact]
    public async Task SequentialReaderBindsOnceAndWaitsForDemandBetweenFullBatches()
    {
        var token = TestContext.Current.CancellationToken;
        using var reader = new SequentialReader([("id", typeof(int)), ("fee", typeof(decimal))],
            [1, 0m], [2, 1.25m], [3, null], [4, 4m], [5, 5m])
        { ExpectedToken = token };
        var fee = Col.Named<NaValue<decimal>>("fee");
        var schema = FrameSchema.Create(fee, Id);
        var batches = reader.ReadBatchesAsync(schema, 2, token);
        Assert.Equal(0, reader.TypeCalls);
        await using var iterator = batches.GetAsyncEnumerator(token);
        Assert.True(await iterator.MoveNextAsync());
        var first = iterator.Current;
        Assert.Equal(2, reader.ReadCalls);
        Assert.True(await iterator.MoveNextAsync());
        Assert.Equal(4, reader.ReadCalls);
        Assert.True(iterator.Current.Column(fee)[0].IsNa);
        Assert.True(await iterator.MoveNextAsync());
        Assert.Equal(5, Assert.Single(iterator.Current.Column(Id)));
        Assert.False(await iterator.MoveNextAsync());
        Assert.Equal(6, reader.ReadCalls);
        Assert.Equal(2, reader.TypeCalls);
        Assert.False(reader.IsClosed);
        Assert.Equal("fee", first[0].Name);
        Assert.Equal<NaValue<decimal>>([0m, 1.25m], first.Column(fee).ToArray());
        Assert.Equal([1, 2], first.Column(Id).ToArray());
    }

    [Fact]
    public async Task AnEmptyResultStillBindsAndLeavesTheNextResultForTheCaller()
    {
        var token = TestContext.Current.CancellationToken;
        using var empty = new DataTable { Locale = System.Globalization.CultureInfo.InvariantCulture };
        empty.Columns.Add("id", typeof(int));
        using var next = empty.Clone();
        next.Rows.Add(42);
        using var reader = new DataTableReader([empty, next]);
        var schema = FrameSchema.Create(Id);
        Assert.Empty(await reader.ReadBatchesAsync(schema, 2, token).ToArrayAsync(token));
        Assert.True(await reader.NextResultAsync(token));
        var result = Assert.Single(await reader.ReadBatchesAsync(schema, 2, token).ToArrayAsync(token));
        Assert.Equal(42, result.Column(Id)[0]);
        Assert.False(reader.IsClosed);
    }

    [Fact]
    public async Task TheRowLimitAppliesAcrossBatches()
    {
        var token = TestContext.Current.CancellationToken;
        using var reader = new SequentialReader([("id", typeof(int))], [1], [2], [3]) { ExpectedToken = token };
        var options = new FrameImportOptions { MaxRows = 2 };
        var batches = reader.ReadBatchesAsync(FrameSchema.Create(Id), 1, options, token);
        await using var iterator = batches.GetAsyncEnumerator(token);
        Assert.True(await iterator.MoveNextAsync());
        Assert.True(await iterator.MoveNextAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => iterator.MoveNextAsync().AsTask());
        Assert.False(reader.IsClosed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public async Task AnInvalidSizeFailsBeforeBinding(int size)
    {
        var token = TestContext.Current.CancellationToken;
        using var reader = new SequentialReader([("id", typeof(int))]);
        var batches = reader.ReadBatchesAsync(FrameSchema.Create(Id), size, token);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("batchSize", () => batches.ToArrayAsync(token).AsTask());
        Assert.Equal(0, reader.TypeCalls);
        Assert.Equal(0, reader.ReadCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationBeforeReadingOrWhileFillingTheNextBatchDoesNotPublishIt(bool before)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int values = 0;
        using var reader = new SequentialReader([("id", typeof(int))], [1], [2], [3], [4])
        {
            ExpectedToken = stop.Token,
            OnValue = () =>
            {
                if (++values == 4)
                {
                    stop.Cancel();
                }
            },
        };
        var batches = reader.ReadBatchesAsync(FrameSchema.Create(Id), 2, stop.Token);
        await using var iterator = batches.GetAsyncEnumerator(stop.Token);
        if (before)
        {
            await stop.CancelAsync();
        }
        else
        {
            Assert.True(await iterator.MoveNextAsync());
            Assert.Equal([1, 2], iterator.Current.Column(Id).ToArray());
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => iterator.MoveNextAsync().AsTask());
        Assert.Equal(before ? 0 : 4, reader.ReadCalls);
        Assert.Equal(before ? 0 : 1, reader.TypeCalls);
        Assert.False(reader.IsClosed);
    }

    [Fact]
    public async Task EnumeratorCancellationStopsEvenAReaderThatWouldIgnoreIt()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var reader = new SequentialReader([("id", typeof(int))], [1], [2]) { ExpectedToken = stop.Token };
        var batches = reader.ReadBatchesAsync(FrameSchema.Create(Id), 1, CancellationToken.None);
        await using var iterator = batches.GetAsyncEnumerator(stop.Token);
        Assert.True(await iterator.MoveNextAsync());
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => iterator.MoveNextAsync().AsTask());
        Assert.Equal(1, reader.ReadCalls);
        Assert.False(reader.IsClosed);
    }
}
