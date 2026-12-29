// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class FrameCleaningTests
{
    [Fact]
    public void RecodingAPresentValueKeepsTheMissingLabelSeparateFromZero()
    {
        static double Normalize(double value) => double.IsNaN(value) ? 0 : value;
        var comparer = EqualityComparer<double>.Create(
            (x, y) => Normalize(x) == Normalize(y), x => Normalize(x).GetHashCode());
        var levels = CategorySet.Create(new HashSet<double>([0, 1], comparer));
        var source = Series.Create([double.NaN, 0.0, 1, double.NaN], "code", levels);
        source.ValueLabels.Add(double.NaN, "Not recorded");
        source.ValueLabels.Add(0, "None");
        source.ValueLabels.Add(1, "Some");
        var code = Col.Named<double>("code");

        var clean = DataFrame.Create(source).WithColumn(code.Recode(new Dictionary<double, double> { [1] = 2 }));
        var result = Assert.IsType<ReadOnlySeries<double>>(clean[0]);
        Assert.Equal([double.NaN, 0.0, 2, double.NaN], result.ToArray());
        Assert.Equal("Not recorded", result.ValueLabels[double.NaN]);
        Assert.Equal("None", result.ValueLabels[0.0]);
        Assert.Equal("Some", result.ValueLabels[2.0]);
        Assert.Equal(2, clean.Profile()[0].DistinctCount);
        Assert.Equal([2, 1, 1], clean.GroupByColumns(code).Summarize(Rows.Count()).Column<int>("count").ToArray());
    }

    [Fact]
    public void NumericConversionsRejectCharacterColumnsInEitherDirection()
    {
        var code = Col.Named<char>("code");
        var number = Col.Named<int>("number");
        var fee = Col.Named<NaValue<decimal>>("fee");

        Assert.Throws<ArgumentException>("column", () => code.ConvertChecked(number));
        Assert.Throws<ArgumentException>("destination", () => number.ConvertChecked(code));
        Assert.Throws<ArgumentException>("column", () => code.ConvertChecked(fee));
        Assert.Throws<ArgumentException>("destination", () => fee.ConvertChecked(code));
    }

    [Fact]
    public void TrimAndRecodeTranslateUnusedLevelsAndLabelsInOrderWithoutMutatingTheSource()
    {
        var site = Col.Named<string>("site");
        var levels = CategorySet.CreateOrdered(" B ", "A", " A ", " unused ");
        var sites = Series.Create([" B ", " A ", "A"], "site", levels);
        sites.ValueLabels.Add(" B ", "Second site");
        sites.ValueLabels.Add(" unused ", "Inactive site");
        var data = DataFrame.Create(sites);
        var trimmed = data.WithColumn(site.Trim());
        var replacements = new Dictionary<string, string> { ["B"] = "A", ["A"] = "C", ["unused"] = "X" };
        var recode = site.Recode(replacements);
        replacements.Clear();
        var result = trimmed.WithColumn(recode);
        var column = Assert.IsType<ReadOnlySeries<string>>(result[0]);
        Assert.Equal(["A", "C", "C"], column.ToArray());
        Assert.True(column.Categories.IsOrdered);
        Assert.Equal(["A", "C", "X"], column.Categories.ToArray());
        Assert.Equal("Second site", column.ValueLabels["A"]);
        Assert.Equal("Inactive site", column.ValueLabels["X"]);
        Assert.Equal(["B", "A", "unused"], Assert.IsType<ReadOnlySeries<string>>(trimmed[0]).Categories.ToArray());
        Assert.Equal(" B ", sites[0]);
        Assert.Equal(4, levels.Count);
        Assert.Equal("Second site", sites.ValueLabels[" B "]);
    }

    [Fact]
    public void AConflictingLabelEvenOnAnUnusedLevelPreventsAMerge()
    {
        var key = Col.Named<string>("site");
        var column = Series.Create(["A"], "site", CategorySet.CreateOrdered("A", " A "));
        column.ValueLabels.Add("A", "Active");
        column.ValueLabels.Add(" A ", "Other");
        var frame = DataFrame.Create(column);
        Assert.Throws<InvalidOperationException>(() => frame.WithColumn(key.Trim()));
        var map = new Dictionary<string, string> { [" A "] = "A" };
        Assert.Throws<InvalidOperationException>(() => frame.WithColumn(key.Recode(map)));
        Assert.Equal(2, column.ValueLabels.Count);
        Assert.Equal("A", column[0]);
    }

    [Fact]
    public void RecodeMatchesTheSourceComparerAndRejectsAmbiguousInstructions()
    {
        var key = Col.Named<string>("site");
        var levels = CategorySet.Create(new HashSet<string>(["A", "B", "C"], StringComparer.OrdinalIgnoreCase));
        var frame = DataFrame.Create(Series.Create(["a", "A", "B"], "site", levels));
        var change = key.Recode(new Dictionary<string, string> { ["a"] = "b" });
        var result = frame.WithColumn(change);
        Assert.Equal(["b", "b", "B"], result.Column(key).ToArray());
        Assert.Equal(1, result.GroupByColumns(key).Count);
        var categories = Assert.IsType<ReadOnlySeries<string>>(result[0]).Categories;
        Assert.Equal(2, categories.Count);
        Assert.True(categories.Contains("c"));
        var conflicting = key.Recode(new Dictionary<string, string> { ["A"] = "C", ["a"] = "B" });
        Assert.Throws<ArgumentException>(() => frame.WithColumn(conflicting));
    }

    [Fact]
    public void NullAndNaStayMissingWhenTrimmingAndOnlyExplicitFillReplacesThem()
    {
        var name = Col.Named<string>("name");
        var code = Col.Named<NaValue<string>>("code");
        var values = new string[] { null!, "  ", " A " };
        NaValue<string>[] optional = [" B ", default, " "];
        var data = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "name"), ReadOnlySeries.Create(optional, "code"));
        var clean = data.WithColumn(name.Trim()).WithColumn(code.Trim());
        Assert.Null(clean.Column(name)[0]);
        Assert.Equal("", clean.Column(name)[1]);
        Assert.Equal<NaValue<string>>(["B", default, ""], clean.Column(code).ToArray());
        Assert.Equal(1, clean.DropMissing(name, code).RowCount);
        var filled = clean.WithColumn(name.FillMissing("?")).WithColumn(code.FillMissing("unknown"));
        Assert.Equal(["?", "", "A"], filled.Column(name).ToArray());
        Assert.Equal<NaValue<string>>(["B", "unknown", ""], filled.Column(code).ToArray());
        Assert.False(clean.Column(code)[1].HasValue);
        Assert.Throws<ArgumentException>(() => code.FillMissing(default));
        Assert.Throws<ArgumentException>(() => code.Recode(new Dictionary<NaValue<string>, NaValue<string>> { ["B"] = default }));
    }

    [Fact]
    public void FillRequiresAPresentCategoryAndPreservesLabels()
    {
        var key = Col.Named<double>("site");
        var source = Series.Create([1.0, double.NaN], "site", CategorySet.CreateOrdered(2.0, 1.0));
        source.ValueLabels.Add(2, "Unknown");
        var frame = DataFrame.Create(source);
        var result = frame.WithColumn(key.FillMissing(2));
        var column = Assert.IsType<ReadOnlySeries<double>>(result[0]);
        Assert.Equal([1.0, 2], column.ToArray());
        Assert.Equal([2.0, 1], column.Categories.ToArray());
        Assert.Equal("Unknown", column.ValueLabels[2]);
        Assert.Throws<ArgumentException>(() => frame.WithColumn(key.FillMissing(3)));
        Assert.Throws<ArgumentException>(() => key.FillMissing(double.NaN));
        Assert.True(double.IsNaN(source[1]));
    }

    [Fact]
    public void CheckedConversionsRejectOutOfRangeAndMissingOutputsThatCannotBeRepresented()
    {
        var value = Col.Named<double>("value");
        var amount = Col.Named<NaValue<decimal>>("amount");
        var number = Col.Named<int>("number");
        var data = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1.75, double.NaN, 3.0], "value"));
        var converted = data.WithColumn(value.ConvertChecked(amount));
        Assert.Equal<NaValue<decimal>>([1.75m, default, 3m], converted.Column(amount).ToArray());
        Assert.Equal([1.75, double.NaN, 3], converted.WithColumn(amount.ConvertChecked(value)).Column(value).ToArray());
        Assert.Throws<OverflowException>(() => data.WithColumn(value.ConvertChecked(number)));
        Assert.Throws<OverflowException>(() => converted.WithColumn(amount.ConvertChecked(number)));
        Assert.Equal([1, 3], data.DropMissing(value).WithColumn(value.ConvertChecked(number)).Column(number).ToArray());
        var large = DataFrame.Create(Series.Create([double.MaxValue], "value"));
        Assert.Throws<OverflowException>(() => large.WithColumn(value.ConvertChecked(Col.Named<float>("single"))));
        Assert.Throws<OverflowException>(() => large.WithColumn(value.ConvertChecked(amount)));
        var integers = DataFrame.Create(Series.Create([256], "number"));
        Assert.Throws<OverflowException>(() => integers.WithColumn(number.ConvertChecked(Col.Named<byte>("byte"))));
        var sentinel = DataFrame.Create(Series.Create([(int)NaInt<byte>.Sentinel], "number"));
        Assert.Throws<OverflowException>(() => sentinel.WithColumn(number.ConvertChecked(Col.Named<NaInt<byte>>("byte"))));
    }
}
