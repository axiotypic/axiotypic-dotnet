// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values;
using Axiotypic.Values.Units;

namespace Axiotypic.Guides;

/// <summary>
/// Checks <c>values/Units-and-missing-values.md</c>. The compiler checks each C# and F# example, because it is also in
/// <c>UnitsGuideExamples.cs</c> or <c>UnitsGuideExamples.fs</c>. The F# tests check the output of the F# examples.
/// </summary>
public class UnitsGuideTests
{
    private const string Page = "Units-and-missing-values.md";

    [Theory]
    [InlineData("csharp", "UnitsGuideExamples.cs")]
    [InlineData("fsharp", "UnitsGuideExamples.fs")]
    public void Every_example_is_in_the_source_that_the_compiler_checks(string language, string file)
    {
        var source = GuidePage.ReadLines(file);
        var examples = GuidePage.Read(Page).Where(block => block.Fence == language).ToArray();

        Assert.NotEmpty(examples);
        Assert.All(examples, example => Assert.True(
            GuidePage.Holds(source, example.Lines), $"The example at line {example.Line} of {Page} is not in {file}:\n{example.Text}"));
    }

    [Fact]
    public void Each_example_is_in_both_languages()
    {
        var fences = GuidePage.Read(Page).Select(block => block.Fence);

        Assert.All(fences.Chunk(2), pair => Assert.Equal(["csharp", "fsharp"], pair));
    }

    [Fact]
    public void Each_example_writes_what_its_comments_say()
    {
        Assert.Equal(["True", "500.5", "1"], Written(examples => examples.AverageVolumes()));
        Assert.Equal(
            ["2 of 3 observed", "1", "", "0.6666666666666666"], Written(examples => examples.ReadMissingVolumes()));
        Assert.Equal(["0.5"], Written(examples => examples.LeaveOutUnsetVolumes()));
        Assert.Equal(["True", "250 mL, 1 L"], Written(examples => examples.OrderVolumes()));
        Assert.Equal(["False", "False", "True"], Written(examples => examples.CompareLengths()));
        Assert.Equal(["0.25", "Inexact", "0.33", "WrongKind"], Written(examples => examples.ConvertDecimals()));
        Assert.Equal(["2", "1", "True"], Written(examples => examples.ReadDates()));
    }

    // The tests below check what the text of the guide says and its examples do not show.

    [Fact]
    public void Lengths_and_masses_store_one_unit_and_volumes_keep_theirs()
    {
        Assert.Equal(1500, Length.FromMeters(1.5).Amount);
        Assert.Equal(2000, Mass.FromKilograms(2).Amount);
        Assert.Equal(1.5, Volume.FromLiters(1.5).Amount);
    }

    [Fact]
    public void A_zero_is_observed_and_lowers_the_mean()
    {
        string[] cells = ["1 L", "1000 mL", "0 L"];
        double?[] liters = [.. cells.Select(
            cell => Volume.Parse(cell, CultureInfo.InvariantCulture).GetValueIn(UnitOfVolume.Liter))];

        Assert.Equal(3, liters.Count(v => v is not null));
        Assert.Equal(2.0 / 3, liters.Average()!.Value, 1e-12);
        Assert.Null(new double?[] { null, null }.Average());
        _ = Assert.Throws<FormatException>(() => Volume.Parse("NA", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void An_unset_volume_stops_a_mean_and_an_unset_length_counts_as_zero()
    {
        Volume[] volumes = [Volume.FromLiters(1), default];
        _ = Assert.Throws<InvalidOperationException>(() => volumes.Average(v => v.GetValueIn(UnitOfVolume.Liter)));
        Assert.Equal(0, volumes[1].Amount);
        Assert.NotEqual(Volume.FromLiters(0), volumes[1]);
        Assert.Null(JsonSerializer.Deserialize<Volume>("\"\"").Units);

        Length[] lengths = [Length.FromMeters(1), default];
        Assert.Equal(0.5, lengths.Average(v => v.GetValueIn(UnitOfLength.Meter)));
    }

    [Fact]
    public void A_refused_conversion_throws()
    {
        var visit = new DecimalQuantity(20m, KnownUnits.Minute);

        _ = Assert.Throws<ArithmeticException>(() => UnitConverter.ConvertExact(visit, KnownUnits.Hour));
        _ = Assert.Throws<ArgumentException>("target", () => UnitConverter.ConvertExact(visit, KnownUnits.Meter));
    }

    [Fact]
    public void Rounding_last_keeps_the_total()
    {
        DecimalQuantity[] visits = [.. Enumerable.Repeat(new DecimalQuantity(20m, KnownUnits.Minute), 3)];

        Assert.Equal(0.99m, visits.Sum(
            v => UnitConverter.ConvertRounded(v, KnownUnits.Hour, 2, MidpointRounding.ToEven).Amount));

        var total = new DecimalQuantity(visits.Sum(v => v.Amount), KnownUnits.Minute);
        Assert.Equal(1m, UnitConverter.ConvertExact(total, KnownUnits.Hour).Amount);
    }

    [Fact]
    public void A_year_and_month_is_not_a_year_date()
    {
        Assert.False(YearDate.TryParse("2024-05", CultureInfo.InvariantCulture, out _));
    }

    private static string[] Written(Action<UnitsGuideExamples> example)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        example(new UnitsGuideExamples(output));
        return output.ToString().Split('\n')[..^1];
    }
}
