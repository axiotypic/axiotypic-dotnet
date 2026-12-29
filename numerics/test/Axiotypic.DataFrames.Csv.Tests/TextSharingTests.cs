// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.DataFrames.Import;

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
