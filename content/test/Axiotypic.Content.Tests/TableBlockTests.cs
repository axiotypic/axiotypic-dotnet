// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>Tables and what they say about themselves.</summary>
public sealed class TableBlockTests
{
    [Fact]
    public void ATableSaysWhenRoundingChangedANumberThatItShows()
    {
        Assert.Equal(
            "Value\n-----\n  0.3\n    2\n\nSome numbers are rounded to 6 significant digits or to a whole number.\n",
            TextContentWriter.Render(Table(ContentOptions.Default, 0.1 + 0.2, 2.0)));
        Assert.Equal("Value\n-----\n  0.3\n    2\n", TextContentWriter.Render(Table(ContentOptions.Default, 0.3, 2.0)));
        Assert.Equal(
            "              Value\n-------------------\n0.30000000000000004\n",
            TextContentWriter.Render(Table(new() { MaxDigits = null }, 0.1 + 0.2)));
        Assert.Contains("1 significant digit or", TextContentWriter.Render(Table(new() { MaxDigits = 1 }, 0.12)), StringComparison.Ordinal);
    }

    [Fact]
    public void ACopyKeepsTheNoteAboutRounding()
    {
        var table = new TableBlock(Table(ContentOptions.Default, 0.1 + 0.2)) { Title = "Values", Notes = ["One value."] };

        Assert.Equal(6, table.RoundedDigits);
        Assert.Equal(
            "Values\n\nValue\n-----\n  0.3\n\nOne value.\nSome numbers are rounded to 6 significant digits or to a whole number.\n",
            TextContentWriter.Render(table));
    }

    [Fact]
    public void ACopyHasEachPropertyOfTheOriginal()
    {
        var table = new TableBlock([new("a")], [["b"]])
        {
            Title = "t",
            EmptyText = "e",
            Notes = ["n"],
            RoundedDigits = 3,
            Omitted = new(1, 2),
            CanDropColumns = true,
        };
        var copy = new TableBlock(table);

        foreach (var property in typeof(TableBlock).GetProperties())
        {
            Assert.Equal(property.GetValue(table), property.GetValue(copy));
        }
    }

    [Fact]
    public void AColumnOfNumbersGoesToTheEndUnlessTheCallerChooses()
    {
        var table = TableBlock.Create(
            ContentOptions.Default,
            [(1, "a", 2.5), (2, "b", (object?)null)],
            new("Integer", row => row.Item1),
            new("Text", row => row.Item2),
            new("Gap", row => row.Item3),
            new("Chosen", row => row.Item1) { Alignment = CellAlignment.Start },
            new("Mixed", row => row.Item1 is 1 ? 1 : "none"),
            new("Empty", _ => null));

        Assert.Equal(
            [CellAlignment.End, CellAlignment.Start, CellAlignment.End, CellAlignment.Start, CellAlignment.Start, CellAlignment.Start],
            table.Columns.Select(column => column.Alignment));
        Assert.Equal("", table.Rows[1][2].ToString());
    }

    [Fact]
    public void AColumnCanHaveAFormatAndAStyle()
    {
        var table = TableBlock.Create(
            ContentOptions.Default,
            [0.12345],
            new("Fixed", value => value) { Format = "F1" },
            new("Strong", value => RichText.Strong("a")));

        Assert.Equal("0.1", table.Rows[0][0].ToString());
        Assert.Null(table.RoundedDigits);
        Assert.Equal(RunStyle.Strong, table.Rows[0][1].Runs[0].Style);
    }

    [Fact]
    public void EachDateInAColumnShowsATimeIfOneHasIt()
    {
        var date = new DateTime(2026, 12, 8);
        Assert.Equal(["2026-12-08", "2026-12-09"], Show(date, date.AddDays(1)));
        Assert.Equal(["2026-12-08 00:00:00", "2026-12-08 09:00:00"], Show(date, date.AddHours(9)));

        static IEnumerable<string> Show(params DateTime[] dates) =>
            TableBlock.Create(ContentOptions.Default, dates, new ContentColumn<DateTime>("a", value => value)).Rows.Select(row => row[0].ToString());
    }

    [Fact]
    public void CreateNeverLeavesOutARow()
    {
        var table = TableBlock.Create(new() { MaxRows = 1 }, Enumerable.Range(0, 100), new ContentColumn<int>("n", n => n));

        Assert.Equal(100, table.Rows.Length);
        Assert.Null(table.Omitted);
    }

    [Theory]
    [InlineData(0, 1, "a\n-\n(1 row not shown)\nb\nc\n")]
    [InlineData(1, 1234567, "a\n-\nb\n(1,234,567 rows not shown)\nc\n")]
    [InlineData(2, 2, "a\n-\nb\nc\n(2 rows not shown)\n")]
    public void ATableSaysWhereRowsAreLeftOutAndHowMany(int index, long count, string expected) =>
        Assert.Equal(expected, TextContentWriter.Render(new TableBlock([new("a")], [["b"], ["c"]]) { Omitted = new(index, count) }));

    [Fact]
    public void ATableRefusesRowsThatDoNotMatchItsColumns()
    {
        Assert.Throws<ArgumentException>("columns", () => new TableBlock([], []));
        Assert.Throws<ArgumentException>("columns", () => new TableBlock([null!], []));
        Assert.Throws<ArgumentException>("rows", () => new TableBlock([new("a")], [["b", "c"]]));
        Assert.Throws<ArgumentException>("rows", () => new TableBlock([new("a")], [[]]));
        Assert.Throws<ArgumentException>("rows", () => new TableBlock([new("a")], [null!]));
        Assert.Throws<ArgumentException>("rows", () => new TableBlock([new("a")], [[null!]]));
        Assert.Throws<ArgumentException>("value", () => new TableBlock([new("a")], []) { Notes = default });
        Assert.Throws<ArgumentException>("value", () => new TableBlock([new("a")], []) { Notes = [null!] });
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new TableBlock([new("a")], []) { Omitted = new(1, 1) });
        Assert.Throws<ArgumentException>("columns", () => TableBlock.Create<int>(ContentOptions.Default, [1]));
        Assert.Throws<ArgumentException>("columns", () => TableBlock.Create<int>(ContentOptions.Default, [1], [null!]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OmittedRows(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OmittedRows(0, 0));
    }

    private static TableBlock Table(ContentOptions options, params double[] values) =>
        TableBlock.Create(options, values, new ContentColumn<double>("Value", value => value));
}
