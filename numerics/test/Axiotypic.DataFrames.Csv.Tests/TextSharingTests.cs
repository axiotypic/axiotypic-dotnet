// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.DataFrames.Import;
using Axiotypic.Testing;

namespace Axiotypic.DataFrames.Csv;

public sealed class TextSharingTests
{
    [Fact]
    public void TenThousandRowsKeepOneStringPerExactNameInEachColumn()
    {
        string[] names = ["site", "Site", " site", "site ", "café", "cafe\u0301", "site\0", "北", "west", "east"];
        var text = new StringBuilder("site,group\n");
        for (int i = 0; i < 10_000; i++)
        {
            string name = names[i % names.Length];
            text.Append(name).Append(',').Append(name).Append('\n');
        }

        var site = Col.Named<string>("site");
        var group = Col.Named<NaValue<string>>("group");
        var schema = FrameSchema.Create(site, group);
        using var input = Text(text.ToString());
        var frame = CsvFrames.ReadFrame(input, schema);
        var sites = frame.Column(site);
        var groups = frame.Column(group);
        Assert.Equal(10_000, frame.RowCount);
        for (int i = 0; i < frame.RowCount; i++)
        {
            int first = i % names.Length;
            Assert.Equal(names[first], sites[i]);
            Assert.Equal(names[first], groups[i].Value);
            Assert.Same(sites[first], sites[i]);
            Assert.Same(groups[first].Value, groups[i].Value);
        }

        Assert.NotSame(sites[0], groups[0].Value);
        input.Position = 0;
        Assert.NotSame(sites[0], CsvFrames.ReadFrame(input, schema).Column(site)[0]);
    }

    [Fact]
    public async Task BatchesShareDecodedTextAndKeepMissingTokensSeparate()
    {
        var site = Col.Named<string>("site");
        var group = Col.Named<NaValue<string>>("group");
        var schema = FrameSchema.Create(site, group);
        var options = CsvOptions.Invariant.WithMissingTokens(group, "NA");
        using var input = Text("site,group\nnorth,\"a\"\"b\"\nsouth,\"NA\"\n\"north\",\"a\"\"b\"\n");
        var batches = new List<ReadOnlyDataFrame>();
        await foreach (var batch in CsvFrames.ReadBatchesAsync(input, schema, 2, options, TestContext.Current.CancellationToken))
        {
            batches.Add(batch);
        }

        Assert.Equal(2, batches.Count);
        Assert.Equal(["north", "south"], batches[0].Column(site).ToArray());
        Assert.False(batches[0].Column(group)[1].HasValue);
        Assert.Equal("a\"b", batches[0].Column(group)[0].Value);
        Assert.Same(batches[0].Column(site)[0], batches[1].Column(site)[0]);
        Assert.Same(batches[0].Column(group)[0].Value, batches[1].Column(group)[0].Value);
    }

    [Fact]
    public void OneMoreRowDoesNotDoubleTheWholeTextColumn()
    {
        const int rows = 65_537;
        var schema = FrameSchema.Create(Col.Named<string>("site"));
        var text = new StringBuilder("site\n");
        text.Insert(text.Length, "east\n", rows);
        using var input = Text(text.ToString());
        long allocated = AllocationCounter.Allocated(() =>
        {
            input.Position = 0;
            return CsvFrames.ReadFrame(input, schema);
        });

        // Allow two columns' worth of temporary references, the final column and 128 KiB for the reader.
        Assert.InRange(allocated, 0, 3L * rows * IntPtr.Size + 128 * 1024);
    }

    [Fact]
    public void RejectedRowsDoNotLeaveGapsAcrossTextBlocks()
    {
        const int rows = 32_771;
        var text = new StringBuilder("site,group,n\n");
        for (int i = 0; i < rows; i++)
        {
            text.Append(i % 2 == 0 ? "east," : "west,").Append(i.ToString(CultureInfo.InvariantCulture))
                .Append(i == 16_384 ? ",bad\n" : ",1\n");
        }

        var site = Col.Named<string>("site");
        var group = Col.Named<NaValue<string>>("group");
        var schema = FrameSchema.Create(site, group, Col.Named<int>("n"));
        var options = new CsvOptions { Limits = new() { MaxRows = rows } };
        using var input = Text(text.ToString());
        var report = CsvFrames.ReadWithReport(input, schema, options);
        Assert.Equal(FrameImportReason.InvalidFormat, Assert.Single(report.Issues).Reason);
        Assert.Equal(rows - 1, report.Frame.RowCount);
        var sites = report.Frame.Column(site);
        var groups = report.Frame.Column(group);
        for (int i = 0; i < report.Frame.RowCount; i++)
        {
            int source = i < 16_384 ? i : i + 1;
            Assert.Equal(source, report.SourceIndices[i]);
            Assert.Equal(source.ToString(CultureInfo.InvariantCulture), groups[i].Value);
            Assert.Same(sites[source % 2], sites[i]);
        }
    }

    [Fact]
    public async Task LargeBatchesKeepTheirOwnRowsAndShareNamesWithTheLastPartialBatch()
    {
        const int size = 20_000;
        var site = Col.Named<string>("site");
        var schema = FrameSchema.Create(site);
        var text = new StringBuilder("site\n");
        for (int i = 0; i < size * 2 + 1; i++)
        {
            text.Append(i % 3 == 0 ? "north\n" : "south\n");
        }

        using var input = Text(text.ToString());
        var batches = new List<ReadOnlyDataFrame>();
        await foreach (var batch in CsvFrames.ReadBatchesAsync(input, schema, size, TestContext.Current.CancellationToken))
        {
            batches.Add(batch);
        }

        Assert.Equal([size, size, 1], batches.Select(batch => batch.RowCount));
        Assert.Equal("north", batches[0].Column(site)[0]);
        Assert.Equal("south", batches[1].Column(site)[0]);
        Assert.Equal("north", batches[1].Column(site)[size - 1]);
        Assert.Same(batches[0].Column(site)[1], batches[2].Column(site)[0]);
    }

    [Fact]
    public void LongFieldsAndRejectedRowsDoNotDisplaceShortNames()
    {
        var site = Col.Named<string>("site");
        var schema = FrameSchema.Create(site, Col.Named<int>("n"));
        string large = new('x', 100_000);
        using var input = Text($"site,n\nnorth,1\nother,bad\n{large},2\n{large},3\nnorth,4");
        var report = CsvFrames.ReadWithReport(input, schema);
        Assert.Equal(FrameImportReason.InvalidFormat, Assert.Single(report.Issues).Reason);
        Assert.Equal([0, 2, 3, 4], report.SourceIndices);
        var names = report.Frame.Column(site);
        Assert.Equal(["north", large, large, "north"], names.ToArray());
        Assert.NotSame(names[1], names[2]);
        Assert.Same(names[0], names[3]);
    }

    [Fact]
    public void AFullLookupStillSharesTheNamesItHolds()
    {
        var site = Col.Named<string>("site");
        string names = string.Join('\n', Enumerable.Range(0, 1_024).Select(i => $"site{i}"));
        using var input = Text($"site\n{names}\n{names}\nother\nother\nsite0");
        var values = CsvFrames.ReadFrame(input, FrameSchema.Create(site)).Column(site);
        for (int i = 0; i < 1_024; i++)
        {
            Assert.Same(values[i], values[i + 1_024]);
        }

        Assert.Equal("other", values[2_048]);
        Assert.Equal("other", values[2_049]);
        Assert.NotSame(values[2_048], values[2_049]);
        Assert.Same(values[0], values[2_050]);
    }

    [Fact]
    public void AColumnStopsSharingAfterNamesGiveWayToDistinctIdentifiers()
    {
        var text = new StringBuilder("site,id\n");
        for (int i = 0; i < 10_000; i++)
        {
            text.Append("north,").Append(i < 5_000 ? "start" : $"id{i}").Append('\n');
        }

        text.Append("north,start");
        using var input = Text(text.ToString());
        var frame = CsvFrames.ReadFrame(input, FrameSchema.Create(Col.Named<string>("site"), Col.Named<string>("id")));
        var sites = frame.Column<string>("site");
        var ids = frame.Column<string>("id");
        Assert.Same(ids[0], ids[4_999]);
        Assert.Equal("id5000", ids[5_000]);
        Assert.Equal("id9999", ids[9_999]);
        Assert.Equal("start", ids[10_000]);
        Assert.NotSame(ids[0], ids[10_000]);
        Assert.Same(sites[0], sites[10_000]);
    }

    private static MemoryStream Text(string text) => new(Encoding.UTF8.GetBytes(text));
}
