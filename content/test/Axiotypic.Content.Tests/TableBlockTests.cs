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

    /// <summary>A note about digits that nobody can see lost would mislead a reader.</summary>
    [Fact]
    public void ATableSaysNothingOfRoundingInAColumnThatItLeavesOut()
    {
        var options = new ContentOptions { MaxColumns = 2 };
        var table = Rounded(options, 3, 1);

        Assert.Equal(6, table.RoundedDigits);
        Assert.Equal("c0  ...  c2\n--  ---  --\n 1  ...   1\n\n1 of 3 columns is not shown.\n", TextContentWriter.Render(table, options));
        Assert.All(InEachFormat(table, options), text =>
        {
            Assert.Equal(0, Count(text, "rounded"));
            Assert.Equal(1, Count(text, "1 of 3 columns is not shown"));
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(null)]
    public void ATableHasOneNoteOfRoundingIfAColumnThatItShowsHasIt(int? most)
    {
        const int Columns = 5;
        var options = new ContentOptions { MaxColumns = most };
        var kept = Math.Min(most ?? Columns, Columns);
        for (var set = 0; set < 1 << Columns; set++)
        {
            int[] rounded = [.. Enumerable.Range(0, Columns).Where(column => (set & (1 << column)) != 0)];
            var table = Rounded(options, Columns, rounded);
            Assert.Equal(rounded.Length > 0 ? 6 : null, table.RoundedDigits);

            // An odd column goes to the start.
            var shows = rounded.Any(column => column < (kept + 1) / 2 || column >= Columns - (kept / 2));
            foreach (var same in new[] { table, new TableBlock(table), new TableBlock(new TableBlock(table) { Title = "t" }) { OmittedRows = new(1, 1) } })
            {
                Assert.All(InEachFormat(same, options), text =>
                {
                    Assert.Equal(shows ? 1 : 0, Count(text, "Some numbers are rounded to 6 significant digits"));
                    Assert.Equal(kept < Columns ? 1 : 0, Count(text, "not shown."));
                });
            }

            // A table that cannot lose a column shows each rounded number.
            Assert.All(
                InEachFormat(new TableBlock(table) { CanDropColumns = false }, options),
                text => Assert.Equal(rounded.Length > 0 ? 1 : 0, Count(text, "Some numbers are rounded")));
        }
    }

    /// <summary>The digits can be lost in a place that only the caller knows, such as a note.</summary>
    [Fact]
    public void ANumberOfDigitsFromTheCallerAlwaysHasItsNote()
    {
        var options = new ContentOptions { MaxColumns = 2 };
        var hidden = Rounded(options, 3, 1);
        TableBlock[] tables =
        [
            new([new("a"), new("b"), new("c")], [["1", "2", "3"]]) { RoundedDigits = 4, CanDropColumns = true },
            new(hidden) { RoundedDigits = 4 },
            new(new TableBlock(hidden) { RoundedDigits = 4 }) { Notes = ["Mine."] },
            new(Rounded(options, 3)) { RoundedDigits = 4 },

            // The caller asks for the note also with the number that the table has already.
            new(Rounded(options with { MaxDigits = 4 }, 3, 1)) { RoundedDigits = 4 },
        ];
        Assert.All(tables, table => Assert.All(InEachFormat(table, options), text =>
        {
            Assert.Equal(1, Count(text, "Some numbers are rounded to 4 significant digits"));
            Assert.Equal(1, Count(text, "1 of 3 columns is not shown"));
        }));
        Assert.All(InEachFormat(tables[2], options), text => Assert.Equal(1, Count(text, "Mine.")));

        // The caller can also say that the numbers need no note.
        var silent = new TableBlock(Rounded(options, 3, 0)) { RoundedDigits = null };
        Assert.All(InEachFormat(silent, options), text => Assert.Equal(0, Count(text, "rounded")));
    }

    [Fact]
    public void ANoteOfTheCallerStaysWhenTheOneAboutRoundingDoesNotApply()
    {
        var options = new ContentOptions { MaxColumns = 2 };
        var table = new TableBlock(Rounded(options, 3, 1)) { Notes = ["Some numbers are rounded by hand."] };

        Assert.Equal(
            "c0  ...  c2\n--  ---  --\n 1  ...   1\n\nSome numbers are rounded by hand.\n1 of 3 columns is not shown.\n",
            TextContentWriter.Render(table, options));
        Assert.All(InEachFormat(table, options), text => Assert.Equal(1, Count(text, "rounded")));
    }

    [Theory]
    [InlineData(0, 40, 1)]
    [InlineData(0, 100, 1)]
    [InlineData(1, 40, 1)]
    [InlineData(1, 100, 1)]
    [InlineData(2, 40, 0)]
    [InlineData(2, 100, 1)]
    [InlineData(5, 40, 1)]
    [InlineData(5, 100, 1)]
    public void ATerminalThatIsTooNarrowForTheRoundedColumnHasNoNote(int rounded, int width, int notes)
    {
        // Each column needs 10 terminal cells and 2 before the next one, so 40 hold the first two, the mark and the last.
        var table = TableBlock.Create(
            ContentOptions.Default,
            [1],
            [.. Enumerable.Range(0, 6).Select(column => new ContentColumn<int>($"column {column}  ", _ => column == rounded ? 1.23456789 : 1))]);
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output) { Terminal = new() { Width = width } })
        {
            page.Write(new TableBlock(table) { CanDropColumns = true });
        }

        var text = output.ToString().ReplaceLineEndings(" ");
        Assert.Equal(notes, Count(text, "Some numbers are rounded"));
        Assert.Equal(width is 40 ? 1 : 0, Count(text, "3 of 6 columns do not fit"));
    }

    [Fact]
    public void ATableWithNoRowsHasNoNoteOfRoundingUnlessTheCallerAsks()
    {
        var table = new TableBlock(TableBlock.Create(ContentOptions.Default, [], new ContentColumn<double>("a", value => value))) { EmptyText = "None." };

        Assert.All(InEachFormat(table, ContentOptions.Default), text => Assert.Equal(0, Count(text, "rounded")));
        Assert.All(InEachFormat(new(table) { RoundedDigits = 6 }, ContentOptions.Default), text => Assert.Equal(1, Count(text, "rounded")));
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
            OmittedRows = new(1, 2),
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
        Assert.Null(table.OmittedRows);
    }

    [Theory]
    [InlineData(0, 1, "a\n-\n(1 row not shown)\nb\nc\n")]
    [InlineData(1, 1234567, "a\n-\nb\n(1,234,567 rows not shown)\nc\n")]
    [InlineData(2, 2, "a\n-\nb\nc\n(2 rows not shown)\n")]
    public void ATableSaysWhereRowsAreLeftOutAndHowMany(int index, long count, string expected) =>
        Assert.Equal(expected, TextContentWriter.Render(new TableBlock([new("a")], [["b"], ["c"]]) { OmittedRows = new(index, count) }));

    /// <summary>Programs that were built before the property had its present name still call the old one.</summary>
    [Fact]
    public void TheObsoleteNameForOmittedRowsGivesTheSameTable()
    {
        var gap = new OmittedRows(1, 2);
        var table = new TableBlock([new("a")], [["b"], ["c"]]);
#pragma warning disable CS0618 // This checks the obsolete name.
        var old = new TableBlock(table) { Omitted = gap };

        Assert.Same(gap, old.OmittedRows);
        Assert.Same(gap, new TableBlock(table) { OmittedRows = gap }.Omitted);
        Assert.Same(gap, new TableBlock(old).Omitted);
        Assert.Null(new TableBlock(old) { Omitted = null }.OmittedRows);
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new TableBlock(table) { Omitted = new(3, 1) });
#pragma warning restore CS0618
        Assert.Equal("a\n-\nb\n(2 rows not shown)\nc\n", TextContentWriter.Render(old));
    }

    [Fact]
    public void TheObsoleteNameForTheFunctionOfAColumnGivesTheSameFunction()
    {
        Func<int, object?> twice = number => number * 2;
        var column = new ContentColumn<int>("a", twice);

        Assert.Same(twice, column.ValueSelector);
#pragma warning disable CS0618 // This checks the obsolete name.
        Assert.Same(twice, column.Value);
#pragma warning restore CS0618
    }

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
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new TableBlock([new("a")], []) { OmittedRows = new(1, 1) });
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new TableBlock([new("a")], []) { RoundedDigits = 0 });
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new TableBlock(Table(ContentOptions.Default, 0.1 + 0.2)) { RoundedDigits = -1 });
        Assert.Throws<ArgumentException>("columns", () => TableBlock.Create<int>(ContentOptions.Default, [1]));
        Assert.Throws<ArgumentException>("columns", () => TableBlock.Create<int>(ContentOptions.Default, [1], [null!]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OmittedRows(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OmittedRows(0, 0));
    }

    /// <summary>A table with one row that can lose columns. Only the columns with these numbers lose digits.</summary>
    private static TableBlock Rounded(ContentOptions options, int columns, params int[] rounded) =>
        new(TableBlock.Create(
            options,
            [1],
            [.. Enumerable.Range(0, columns).Select(column => new ContentColumn<int>($"c{column}", _ => rounded.Contains(column) ? 1.23456789 : 1))]))
        {
            CanDropColumns = true,
        };

    /// <summary>The table as text, for a wide terminal, as Markdown and as HTML.</summary>
    private static string[] InEachFormat(TableBlock table, ContentOptions options)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output, options) { Terminal = new() { Width = 200, UsesEscapes = true } })
        {
            page.Write(table);
        }

        return
        [
            TextContentWriter.Render(table, options),
            output.ToString(),
            MarkdownContentWriter.Render(table, options),
            HtmlContentWriter.Render(table, options),
        ];
    }

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    private static TableBlock Table(ContentOptions options, params double[] values) =>
        TableBlock.Create(options, values, new ContentColumn<double>("Value", value => value));
}
