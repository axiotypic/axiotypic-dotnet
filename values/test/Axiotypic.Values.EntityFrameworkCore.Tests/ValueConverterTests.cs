// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Values.Text;
using Axiotypic.Values.Units;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore.Tests;

public sealed class ValueConverterTests
{
    public static TheoryData<ValueConverter, object, object> StoredForms => new()
    {
        { AgeInMonthsToInt16Converter.Default, new AgeInMonths(3, 6), (short)42 },
        { AgeInMonthsToInt16Converter.Default, new AgeInMonths(short.MinValue), short.MinValue },
        { AgeInMonthsToInt16Converter.Default, new AgeInMonths(short.MaxValue), short.MaxValue },
        { AgeInMonthsToInt32Converter.Default, new AgeInMonths(3, 6), 42 },
        { AlphaCodeToStringConverter.Default, AlphaCode.ParseInvariant("Abc"), "Abc" },
        { AlphaNumericCodeToStringConverter.Default, AlphaNumericCode.ParseInvariant("A1b2"), "A1b2" },
        { BinaryValueToBase64StringConverter.Default, new BinaryValue([0, 1, 255]), "AAH/" },
        { CodeToStringConverter.Default, new Code("A-1/b"), "A-1/b" },
        { DateMonthOnlyToDateOnlyConverter.Default, new DateMonthOnly(new DateOnly(2026, 12, 22)), new DateOnly(2026, 12, 1) },
        { EmailAddressToStringConverter.Default, new EmailAddress("Ada@example.org"), "Ada@example.org" },
        { IdentifierToStringConverter.Default, Identifier.ParseInvariant("cat_YTRBuEVPtNac6vF"), "cat_YTRBuEVPtNac6vF" },
        { LabelToStringConverter.Default, Label.ParseInvariant("Ünïcödé, label"), "Ünïcödé, label" },
        { LengthToDoubleConverter.Default, Length.FromMillimeters(123.456), 123.456 },
        { LikePatternToStringConverter.Default, new LikePattern("/reports/*"), "/reports/*" },
        { MassToDoubleConverter.Default, Mass.FromGrams(76.5), 76.5 },
        { TagToStringConverter.Default, new Tag("stage:(2)/b"), "stage:(2)/b" },
        { UriAsciiPathToStringConverter.Default, UriAsciiPath.ParseInvariant("home/subdir"), "home/subdir" },
        { UriSlugToStringConverter.Default, UriSlug.ParseInvariant("home-page"), "home-page" },
        { YearDateToStringConverter.Default, YearDate.Empty, "" },
        { YearDateToStringConverter.Default, new YearDate(1), "0001" },
        { YearDateToStringConverter.Default, new YearDate(2026), "2026" },
        { YearDateToStringConverter.Default, new YearDate(2026, 12, 22), "2026-12-22" },
    };

    [Theory]
    [MemberData(nameof(StoredForms))]
    public void Value_has_the_documented_stored_form_and_reads_back(ValueConverter converter, object value, object stored)
    {
        ArgumentNullException.ThrowIfNull(converter);

        Assert.Equal(stored, converter.ConvertToProvider(value));
        Assert.Equal(value, converter.ConvertFromProvider(stored));
    }

    [Theory]
    [MemberData(nameof(StoredForms))]
    public void Stored_form_does_not_depend_on_the_current_culture(ValueConverter converter, object value, object stored)
    {
        ArgumentNullException.ThrowIfNull(converter);

        var previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");

            Assert.Equal(stored, converter.ConvertToProvider(value));
            Assert.Equal(value, converter.ConvertFromProvider(stored));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Binary_value_is_stored_as_its_bytes()
    {
        byte[] bytes = [0, 1, 255];

        var value = BinaryValueToByteArrayConverter.FromStore(bytes);
        bytes[0] = 99;
        var stored = BinaryValueToByteArrayConverter.ToStore(value);
        Assert.Equal(new byte[] { 0, 1, 255 }, stored);
        stored[1] = 99;
        Assert.Equal(new BinaryValue([0, 1, 255]), value);
    }

    public static TheoryData<ValueConverter, string> InvalidText => new()
    {
        { AlphaCodeToStringConverter.Default, "a1" },
        { AlphaNumericCodeToStringConverter.Default, "a b" },
        { BinaryValueToBase64StringConverter.Default, "not base 64" },
        { CodeToStringConverter.Default, new string('a', 200) },
        { EmailAddressToStringConverter.Default, "no-at-sign" },
        { IdentifierToStringConverter.Default, "not an identifier" },
        { TagToStringConverter.Default, "two words" },
        { UriSlugToStringConverter.Default, "Home" },
        { YearDateToStringConverter.Default, "last year" },
    };

    [Theory]
    [MemberData(nameof(InvalidText))]
    public void Text_that_is_not_valid_for_the_type_throws(ValueConverter converter, string stored)
    {
        Assert.Throws<FormatException>(() => converter.ConvertFromProvider(stored));
    }

    [Theory]
    [InlineData(short.MaxValue + 1)]
    [InlineData(short.MinValue - 1)]
    public void Age_outside_the_column_range_throws(int months)
    {
        Assert.Throws<OverflowException>(() => AgeInMonthsToInt16Converter.ToStore(new AgeInMonths(months)));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Nonfinite_stored_quantities_are_rejected(double amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LengthToDoubleConverter.FromStore(amount));
        Assert.Throws<ArgumentOutOfRangeException>(() => MassToDoubleConverter.FromStore(amount));
    }

    [Fact]
    public void Null_is_passed_through()
    {
        Assert.Null(TagToStringConverter.Default.ConvertToProvider(null));
        Assert.Null(TagToStringConverter.Default.ConvertFromProvider(null));
    }
}
