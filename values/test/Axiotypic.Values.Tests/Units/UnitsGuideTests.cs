// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Units;

// The examples in values/Units-and-missing-values.md. Change both together.
public class UnitsGuideTests
{
    [Fact]
    public void Averaging_amounts_mixes_units_and_averaging_liters_does_not()
    {
        Volume[] volumes = [Volume.FromLiters(1), Volume.FromMilliliters(1000)];

        Assert.True(volumes[0] == volumes[1]);
        Assert.Equal(500.5, volumes.Average(v => v.Amount));
        Assert.Equal(1, volumes.Average(v => v.GetValueIn(UnitOfVolume.Liter)));
    }

    [Fact]
    public void Lengths_and_masses_store_one_unit_and_volumes_keep_theirs()
    {
        Assert.Equal(1500, Length.FromMeters(1.5).Amount);
        Assert.Equal(2000, Mass.FromKilograms(2).Amount);
        Assert.Equal(1.5, Volume.FromLiters(1.5).Amount);
    }

    [Fact]
    public void A_missing_row_lowers_the_count_and_a_zero_lowers_the_mean()
    {
        var missing = ReadLiters("1 L", "1000 mL", "");
        Assert.Equal(2, missing.Count(v => v is not null));
        Assert.Equal(1, missing.Average());
        Assert.Null(MeanIfComplete(missing));
        Assert.Equal(2.0 / 3, missing.Average(v => v ?? 0), 1e-12);

        var zero = ReadLiters("1 L", "1000 mL", "0 L");
        Assert.Equal(3, zero.Count(v => v is not null));
        Assert.Equal(2.0 / 3, MeanIfComplete(zero)!.Value, 1e-12);

        Assert.Null(ReadLiters("", " ").Average());
        _ = Assert.Throws<FormatException>(() => ReadLiters("1 L", "NA"));

        static double? MeanIfComplete(double?[] liters) => liters.Contains(null) ? null : liters.Average();
    }

    [Fact]
    public void A_volume_that_was_never_set_cannot_enter_a_mean_by_mistake()
    {
        Volume[] loaded = [Volume.FromLiters(1), default, Volume.FromLiters(0)];
        _ = Assert.Throws<InvalidOperationException>(() => loaded.Average(v => v.GetValueIn(UnitOfVolume.Liter)));
        Assert.Equal(0, loaded[1].Amount);
        Assert.NotEqual(loaded[2], loaded[1]);
        Assert.Null(JsonSerializer.Deserialize<Volume>("\"\"").Units);

        Volume?[] volumes = [.. loaded.Select(v => v.Units is null ? (Volume?)null : v)];
        Assert.Equal(0.5, volumes.Average(v => v?.GetValueIn(UnitOfVolume.Liter)));

        // A length has no such state, so its default counts as zero.
        Length[] lengths = [Length.FromMeters(1), default];
        Assert.Equal(0.5, lengths.Average(v => v.GetValueIn(UnitOfLength.Meter)));
    }

    [Fact]
    public void Decimal_quantities_are_equal_only_in_the_same_unit()
    {
        Assert.False(Length.FromMeters(1.001) == Length.FromMillimeters(1001));

        var meters = new DecimalQuantity(1.001m, KnownUnits.Meter);
        var millimeters = new DecimalQuantity(1001m, KnownUnits.Millimeter);

        Assert.False(meters == millimeters);
        Assert.True(UnitConverter.ConvertExact(meters, KnownUnits.Millimeter) == millimeters);
    }

    [Fact]
    public void A_conversion_is_exact_or_rounded_on_request_or_refused()
    {
        var dose = new DecimalQuantity(250m, KnownUnits.Gram);
        Assert.Equal(0.25m, UnitConverter.ConvertExact(dose, KnownUnits.Kilogram).Amount);

        var visit = new DecimalQuantity(20m, KnownUnits.Minute);
        Assert.False(UnitConverter.TryConvertExact(visit, KnownUnits.Hour, out _, out var repeating));
        Assert.Equal(ConversionError.Inexact, repeating);
        _ = Assert.Throws<ArithmeticException>(() => UnitConverter.ConvertExact(visit, KnownUnits.Hour));

        var hours = UnitConverter.ConvertRounded(visit, KnownUnits.Hour, 2, MidpointRounding.ToEven);
        Assert.Equal(0.33m, hours.Amount);

        Assert.False(UnitConverter.TryConvertExact(dose, KnownUnits.Meter, out _, out var mismatch));
        Assert.Equal(ConversionError.WrongKind, mismatch);
        _ = Assert.Throws<ArgumentException>("target", () => UnitConverter.ConvertExact(dose, KnownUnits.Meter));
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
    public void A_year_alone_has_no_full_date()
    {
        string[] cells = ["2024-05-17", "2024", ""];
        YearDate[] dates = [.. cells.Select(cell => YearDate.Parse(cell, CultureInfo.InvariantCulture))];

        Assert.Equal(2, dates.Count(date => !date.IsEmpty));
        Assert.Equal(new DateOnly(2024, 5, 17), Assert.Single(dates, date => date.FullDate is not null).FullDate);
        Assert.Equal(new DateOnly(2024, 1, 1), dates[1].ToDateOnly());
        Assert.False(YearDate.TryParse("2024-05", CultureInfo.InvariantCulture, out _));
    }

    private static double?[] ReadLiters(params string[] cells) =>
        [.. cells.Select(cell => Read(cell)?.GetValueIn(UnitOfVolume.Liter))];

    private static Volume? Read(string cell) =>
        string.IsNullOrWhiteSpace(cell) ? null : Volume.Parse(cell, CultureInfo.InvariantCulture);
}
