// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Units;

/// <summary>Checks the factories and the conversion to a number that <see cref="Length"/>, <see cref="Mass"/> and
/// <see cref="Volume"/> share.</summary>
public class QuantityFactoryTests
{
    // Half of the largest finite number. Any scale above two takes it out of range.
    private const double Large = double.MaxValue / 2;

    private const double TwoToMinus500 = 3.054936363499605e-151;
    private const double TwoToMinus600 = 2.409919865102884e-181;
    private const double TwoToMinus700 = 1.90109156629516e-211;
    private const double TwoToMinus1000 = 9.332636185032189e-302;

    private static readonly (UnitOfLength Unit, Func<double, Length> Create, string Parameter, double Millimeters)[] s_lengths =
    [
        (UnitOfLength.Millimeter, Length.FromMillimeters, "mm", 2),
        (UnitOfLength.Centimeter, Length.FromCentimeters, "cm", 20),
        (UnitOfLength.Meter, Length.FromMeters, "m", 2_000),
        (UnitOfLength.Kilometer, Length.FromKilometers, "km", 2_000_000),
    ];

    // The pound is 0.45359237 kg and the ounce a sixteenth of it, by the international agreement of 1959.
    private static readonly (UnitOfMass Unit, Func<double, Mass> Create, string Parameter, double Grams)[] s_masses =
    [
        (UnitOfMass.Milligram, Mass.FromMilligrams, "mg", 0.002),
        (UnitOfMass.Gram, Mass.FromGrams, "g", 2),
        (UnitOfMass.Kilogram, Mass.FromKilograms, "kg", 2_000),
        (UnitOfMass.Ounce, Mass.FromOunces, "oz", 56.69904625),
        (UnitOfMass.Pound, Mass.FromPounds, "lb", 907.18474),
    ];

    private static readonly (UnitOfVolume Unit, Func<double, Volume> Create, double Microliters)[] s_volumes =
    [
        (UnitOfVolume.Microliter, Volume.FromMicroliters, 2),
        (UnitOfVolume.Milliliter, Volume.FromMilliliters, 2_000),
        (UnitOfVolume.Liter, Volume.FromLiters, 2_000_000),
        (UnitOfVolume.CubicMillimeter, Volume.FromCubicMillimeters, 2),
        (UnitOfVolume.CubicCentimeter, Volume.FromCubicCentimeters, 2_000),
        (UnitOfVolume.CubicMeter, Volume.FromCubicMeters, 2_000_000_000),
    ];

    [Fact]
    public void Each_length_unit_has_a_factory_that_agrees_with_From_and_TryParse()
    {
        foreach (var (unit, create, _, millimeters) in s_lengths)
        {
            var length = create(2);

            Assert.Equal(millimeters, length.Amount);
            Assert.Equal(length, Length.From(2, unit));
            Assert.True(Length.TryParse($"2 {unit.Abbreviation}", CultureInfo.InvariantCulture, out var parsed));
            Assert.Equal(length, parsed);
            Assert.Equal(2, length.GetValueIn(unit));
            Assert.Equal(2, length.ConvertValueTo(unit));
            Assert.Equal(millimeters, length.GetValueIn(UnitOfLength.Millimeter));
        }
    }

    [Fact]
    public void Each_mass_unit_has_a_factory_that_agrees_with_From_and_Parse()
    {
        foreach (var (unit, create, _, grams) in s_masses)
        {
            var mass = create(2);

            Assert.Equal(grams, mass.Amount);
            Assert.Equal(mass, Mass.From(2, unit));
            Assert.Equal(mass, Mass.Parse($"2 {unit.Abbreviation}", CultureInfo.InvariantCulture));
            Assert.Equal(2, mass.GetValueIn(unit));
            Assert.Equal(2, mass.ConvertValueTo(unit));
            Assert.Equal(grams, mass.GetValueIn(UnitOfMass.Gram));
        }
    }

    [Fact]
    public void Each_volume_unit_has_a_factory_that_agrees_with_From_and_Parse()
    {
        foreach (var (unit, create, microliters) in s_volumes)
        {
            foreach (var volume in (Volume[])[
                create(2),
                Volume.From(2, unit),
                Volume.Parse($"2 {unit.Abbreviation}", CultureInfo.InvariantCulture)])
            {
                Assert.Equal(2, volume.Amount);
                Assert.Same(unit, volume.Units);
                Assert.Equal(2, volume.GetValueIn(unit));
                Assert.Equal(2, volume.ConvertValueTo(unit));
                Assert.Equal(microliters, volume.GetValueIn(UnitOfVolume.Microliter));
            }
        }
    }

    [Fact]
    public void The_older_volume_factories_give_the_same_amount_and_unit()
    {
        AssertSame(Volume.CubicMeter(amount: 2.5), Volume.FromCubicMeters(amount: 2.5));
        AssertSame(Volume.CubicCentimeter(amount: 2.5), Volume.FromCubicCentimeters(amount: 2.5));
        AssertSame(Volume.Liter(amount: 2.5), Volume.FromLiters(amount: 2.5));
        AssertSame(Volume.Milliliter(amount: 2.5), Volume.FromMilliliters(amount: 2.5));

        static void AssertSame(Volume expected, Volume actual)
        {
            Assert.Equal(expected.Amount, actual.Amount);
            Assert.Same(expected.Units, actual.Units);
        }
    }

    [Fact]
    public void A_factory_refuses_an_amount_that_is_not_finite_in_base_units()
    {
        foreach (var (unit, create, parameter, _) in s_lengths)
        {
            AssertRefuses(unit, amount => create(amount), parameter);
            AssertRefuses(unit, amount => Length.From(amount, unit), "amount");
        }

        foreach (var (unit, create, parameter, _) in s_masses)
        {
            AssertRefuses(unit, amount => create(amount), parameter);
            AssertRefuses(unit, amount => Mass.From(amount, unit), "amount");
        }

        foreach (var (unit, create, _) in s_volumes)
        {
            AssertRefuses(unit, amount => create(amount), "amount");
            AssertRefuses(unit, amount => Volume.From(amount, unit), "amount");
        }

        static void AssertRefuses(UnitOfMeasure<double> unit, Action<double> create, string parameter)
        {
            foreach (var amount in (double[])[double.NaN, double.PositiveInfinity, double.NegativeInfinity])
            {
                _ = Assert.Throws<ArgumentOutOfRangeException>(parameter, () => create(amount));
            }

            if (unit.BaseUnits > 2)
            {
                var exception = Assert.Throws<ArgumentOutOfRangeException>(parameter, () => create(Large));
                Assert.Equal(Large, exception.ActualValue);
                _ = Assert.Throws<ArgumentOutOfRangeException>(parameter, () => create(-Large));
            }
            else
            {
                create(Large);
            }
        }
    }

    [Fact]
    public void A_factory_stores_negative_zero_as_zero()
    {
        foreach (var (unit, create, _, _) in s_lengths)
        {
            AssertPositiveZero(create(-0d).Amount, Length.From(-0d, unit).Amount, Length.From(-0d, unit).GetValueIn(unit));
        }

        foreach (var (unit, create, _, _) in s_masses)
        {
            AssertPositiveZero(create(-0d).Amount, Mass.From(-0d, unit).Amount, Mass.From(-0d, unit).GetValueIn(unit));
        }

        foreach (var (unit, create, _) in s_volumes)
        {
            AssertPositiveZero(create(-0d).Amount, Volume.From(-0d, unit).Amount, Volume.From(-0d, unit).GetValueIn(unit));
        }

        static void AssertPositiveZero(params double[] amounts)
        {
            Assert.All(amounts, static amount => Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(amount)));
        }
    }

    [Fact]
    public void A_null_unit_is_refused_by_name()
    {
        _ = Assert.Throws<ArgumentNullException>("unit", static () => Length.From(double.NaN, null!));
        _ = Assert.Throws<ArgumentNullException>("unit", static () => Mass.From(double.NaN, null!));
        _ = Assert.Throws<ArgumentNullException>("unit", static () => Volume.From(double.NaN, null!));

        _ = Assert.Throws<ArgumentNullException>("unit", static () => Length.Zero.GetValueIn(null!));
        _ = Assert.Throws<ArgumentNullException>("unit", static () => Mass.Zero.GetValueIn(null!));
        _ = Assert.Throws<ArgumentNullException>("unit", static () => default(Volume).GetValueIn(null!));

        _ = Assert.Throws<ArgumentNullException>("unitOfLength", static () => Length.Zero.ConvertValueTo(null!));
        _ = Assert.Throws<ArgumentNullException>("unitOfMass", static () => Mass.Zero.ConvertValueTo(null!));
        _ = Assert.Throws<ArgumentNullException>("unitOfVolume", static () => default(Volume).ConvertValueTo(null!));
    }

    [Fact]
    public void GetValueIn_throws_for_a_default_volume()
    {
        _ = Assert.Throws<InvalidOperationException>(static () => default(Volume).GetValueIn(UnitOfVolume.Liter));
    }

    [Fact]
    public void GetValueIn_keeps_the_amount_when_the_scales_are_equal()
    {
        // Multiplying this amount by 1,000 and then dividing would round it up by one bit.
        const double Amount = 0.0021;
        Assert.NotEqual(Amount, Amount * 1000 / 1000);

        Assert.Equal(Amount, Volume.FromMilliliters(Amount).GetValueIn(UnitOfVolume.CubicCentimeter));
        Assert.Equal(Amount, Volume.FromCubicCentimeters(Amount).GetValueIn(UnitOfVolume.Milliliter));
        Assert.Equal(Amount, Volume.FromMicroliters(Amount).GetValueIn(UnitOfVolume.CubicMillimeter));
        Assert.Equal(Amount, Volume.FromCubicMillimeters(Amount).GetValueIn(UnitOfVolume.Microliter));
        Assert.Equal(Amount, Mass.FromGrams(Amount).GetValueIn(new UnitOfMass(1, "gramme", "gr")));
    }

    [Fact]
    public void GetValueIn_is_infinite_when_the_number_is_too_large()
    {
        Assert.Equal(double.PositiveInfinity, Mass.FromGrams(Large).GetValueIn(UnitOfMass.Milligram));
        Assert.Equal(double.NegativeInfinity,
            Volume.FromMicroliters(-Large).GetValueIn(new UnitOfVolume(0.001, "nanoliter", "nL")));
    }

    // The microliters round to zero or to few digits, but the amount in the other unit does not. Each scale and amount is
    // a power of two or a small multiple of one, so the expected number is easy to work out by hand.
    [Theory]
    [InlineData(double.Epsilon, 0.5, 0.25, 2 * double.Epsilon)]
    [InlineData(-double.Epsilon, 0.5, 0.25, -2 * double.Epsilon)]
    [InlineData(3 * double.Epsilon, 0.5, 0.25, 6 * double.Epsilon)]
    [InlineData(double.Epsilon, 1.5, 0.25, 6 * double.Epsilon)]
    [InlineData(TwoToMinus600, TwoToMinus600, TwoToMinus700, TwoToMinus500)]
    [InlineData(TwoToMinus1000, TwoToMinus1000, TwoToMinus1000 * 3, TwoToMinus1000 / 3)]
    [InlineData(0, 0.5, 0.25, 0)]
    public void GetValueIn_keeps_an_amount_that_is_tiny_in_microliters(
        double amount, double from, double to, double expected)
    {
        var volume = Volume.From(amount, new UnitOfVolume(from, "source", "s"));

        Assert.Equal(expected, volume.GetValueIn(new UnitOfVolume(to, "target", "t")));
    }

    [Fact]
    public void A_mass_in_a_custom_unit_is_stored_in_grams()
    {
        var stone = new UnitOfMass(6350.29318, "Stone", "st");
        var mass = Mass.From(2, stone);

        Assert.Equal(12700.58636, mass.Amount);
        Assert.Same(UnitOfMass.Gram, mass.Units);
        Assert.Equal(2, mass.GetValueIn(stone));
        Assert.Equal("\"12700.58636g\"", JsonSerializer.Serialize(mass));
        Assert.Equal(mass, JsonSerializer.Deserialize<Mass>(JsonSerializer.Serialize(mass)));
        Assert.False(Mass.TryParse(mass.ToString(null, CultureInfo.InvariantCulture, stone), out _));
        _ = Assert.Throws<ArgumentOutOfRangeException>("amount", () => Mass.From(Large, stone));
    }

    [Fact]
    public void A_volume_keeps_a_custom_unit_except_in_Json()
    {
        var cup = new UnitOfVolume(250_000, "metric cup", "cup");
        var volume = Volume.From(2, cup);

        Assert.Equal(2, volume.Amount);
        Assert.Same(cup, volume.Units);
        Assert.Equal(500, volume.GetValueIn(UnitOfVolume.Milliliter));
        Assert.Equal(Volume.FromMilliliters(500), volume);
        Assert.Equal("2 cup", volume.ToString(CultureInfo.InvariantCulture));
        Assert.False(Volume.TryParse(volume.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, out _));
        _ = Assert.Throws<ArgumentOutOfRangeException>("amount", () => Volume.From(Large, cup));

        AssertJson("500000 μL", volume);
    }

    // Each abbreviation is one that the parser reads as a built-in unit, or that holds a space.
    [Theory]
    [InlineData(4_546_090, "gallon", "L", "9092180 μL")]
    [InlineData(1_000_000, "Liter", "L", "2000000 μL")]
    [InlineData(1_000_000_000, "stere", "cubic meter", "2000000000 μL")]
    [InlineData(0.5, "drop", "fluid mL", "1 μL")]
    public void Json_keeps_a_volume_whose_custom_unit_looks_like_a_built_in_one(
        double scale, string name, string abbreviation, string expected)
    {
        AssertJson(expected, Volume.From(2, new UnitOfVolume(scale, name, abbreviation)));
    }

    [Fact]
    public void Text_in_a_custom_unit_can_be_read_as_a_built_in_one()
    {
        var volume = Volume.From(2, new UnitOfVolume(4_546_090, "gallon", "L"));

        Assert.True(Volume.TryParse(volume.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, out var read));
        Assert.Equal(Volume.FromLiters(2), read);
        Assert.NotEqual(volume, read);
    }

    [Fact]
    public void Json_keeps_the_unit_of_a_volume_in_any_built_in_unit()
    {
        foreach (var (unit, create, _) in s_volumes)
        {
            var volume = create(2.5);
            AssertJson($"2.5 {unit.Abbreviation}", volume);
            Assert.Same(unit, JsonSerializer.Deserialize<Volume>(JsonSerializer.Serialize(volume)).Units);
        }

        // A separate instance that equals the built-in unit
        AssertJson("2.5 L", Volume.From(2.5, new UnitOfVolume(1_000_000, "liter", "L")));
    }

    [Fact]
    public void A_negative_volume_that_rounds_to_zero_microliters_hashes_like_zero()
    {
        // A tenth of the smallest number rounds to negative zero, which equals zero but has other bits.
        var volume = Volume.From(-double.Epsilon, new UnitOfVolume(0.1, "drop", "dr"));
        var zero = Volume.FromLiters(0);

        Assert.Equal(zero, volume);
        Assert.Equal(zero.GetHashCode(), volume.GetHashCode());
        Assert.Equal(zero.GetRepeatableHashCode(), volume.GetRepeatableHashCode());
        AssertJson("0 μL", volume);
    }

    [Fact]
    public void Text_in_microliters_reads_back_as_an_equal_volume()
    {
        // In milliliters, this amount is rounded and the volume that is read back is not equal.
        var volume = Volume.From(0.0161, new UnitOfVolume(250_000, "metric cup", "cup"));

        Assert.NotEqual(volume, ReadBack(UnitOfVolume.Milliliter));
        Assert.Equal(volume, ReadBack(UnitOfVolume.Microliter));

        Volume ReadBack(UnitOfVolume unit)
        {
            return Volume.Parse(volume.ToString(null, CultureInfo.InvariantCulture, unit), CultureInfo.InvariantCulture);
        }
    }

    private static void AssertJson(string expected, Volume volume)
    {
        // The default encoder escapes the μ.
        var json = JsonSerializer.Serialize(volume);
        Assert.Equal(JsonSerializer.Serialize(expected), json);

        var read = JsonSerializer.Deserialize<Volume>(json);
        Assert.Equal(volume, read);
        Assert.Equal(volume.GetHashCode(), read.GetHashCode());
        Assert.Equal(volume.GetRepeatableHashCode(), read.GetRepeatableHashCode());
    }
}
