// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// The type-tag helpers of <see cref="Series"/> for all tags, and the tags a series of each
/// element type reports.
/// </summary>
public sealed class SeriesTypeTagCoverageTests
{
    private const SeriesDataType UndefinedTag = (SeriesDataType)200;

    // Tag, element type, JSON label, numeric, nullable.
    public static TheoryData<SeriesDataType, Type, string, bool, bool> Tags => new()
    {
        { SeriesDataType.Float64, typeof(double), "float64", true, false },
        { SeriesDataType.Float32, typeof(float), "float32", true, false },
        { SeriesDataType.Float16, typeof(Half), "float16", true, false },
        { SeriesDataType.Int64, typeof(long), "int64", true, false },
        { SeriesDataType.UInt64, typeof(ulong), "uint64", true, false },
        { SeriesDataType.Int32, typeof(int), "int32", true, false },
        { SeriesDataType.UInt32, typeof(uint), "uint32", true, false },
        { SeriesDataType.Int16, typeof(short), "int16", true, false },
        { SeriesDataType.UInt16, typeof(ushort), "uint16", true, false },
        { SeriesDataType.Int8, typeof(sbyte), "int8", true, false },
        { SeriesDataType.UInt8, typeof(byte), "uint8", true, false },
        { SeriesDataType.DateTime64, typeof(DateTime64), "datetime64", true, false },
        { SeriesDataType.DateTime, typeof(DateTime), "datetime", false, false },
        { SeriesDataType.DateTimeOffset, typeof(DateTimeOffset), "datetimeoffset", false, false },
        { SeriesDataType.Bool, typeof(bool), "bool", false, false },
        { SeriesDataType.Char, typeof(char), "char", false, false },
        { SeriesDataType.String, typeof(string), "string", false, false },
        { SeriesDataType.NaFloat64, typeof(NaFloat<double>), "na_float64", true, true },
        { SeriesDataType.NaFloat32, typeof(NaFloat<float>), "na_float32", true, true },
        { SeriesDataType.NaFloat16, typeof(NaFloat<Half>), "na_float16", true, true },
        { SeriesDataType.NaInt64, typeof(NaInt<long>), "na_int64", true, true },
        { SeriesDataType.NaUInt64, typeof(NaInt<ulong>), "na_uint64", true, true },
        { SeriesDataType.NaInt32, typeof(NaInt<int>), "na_int32", true, true },
        { SeriesDataType.NaUInt32, typeof(NaInt<uint>), "na_uint32", true, true },
        { SeriesDataType.NaInt16, typeof(NaInt<short>), "na_int16", true, true },
        { SeriesDataType.NaUInt16, typeof(NaInt<ushort>), "na_uint16", true, true },
        { SeriesDataType.NaInt8, typeof(NaInt<sbyte>), "na_int8", true, true },
        { SeriesDataType.NaUInt8, typeof(NaInt<byte>), "na_uint8", true, true },
        { SeriesDataType.NaDateTime64, typeof(NaInt<DateTime64>), "na_datetime64", true, true },
        { SeriesDataType.NaDateTime, typeof(NaValue<DateTime>), "na_datetime", false, true },
        { SeriesDataType.NaDateTimeOffset, typeof(NaValue<DateTimeOffset>), "na_datetimeoffset", false, true },
        { SeriesDataType.NaBool, typeof(NaValue<bool>), "na_bool", false, true },
        { SeriesDataType.NaChar, typeof(NaValue<char>), "na_char", false, true },
        { SeriesDataType.NaString, typeof(NaValue<string>), "na_string", false, true },
        { SeriesDataType.Int128, typeof(Int128), "int128", true, false },
        { SeriesDataType.UInt128, typeof(UInt128), "uint128", true, false },
        { SeriesDataType.NaInt128, typeof(NaInt<Int128>), "na_int128", true, true },
        { SeriesDataType.NaUInt128, typeof(NaInt<UInt128>), "na_uint128", true, true },
        { SeriesDataType.Decimal, typeof(decimal), "decimal", true, false },
        { SeriesDataType.NaDecimal, typeof(NaValue<decimal>), "na_decimal", true, true },
        { SeriesDataType.DateOnly, typeof(DateOnly), "date", false, false },
        { SeriesDataType.NaDateOnly, typeof(NaValue<DateOnly>), "na_date", false, true },
    };

    [Fact]
    public void TheTable_HasARowForEachTag()
    {
        var tags = Tags.Select(row => row.Data.Item1).ToArray();

        Assert.Equal(42, Enum.GetValues<SeriesDataType>().Length);
        Assert.Equal(Enum.GetValues<SeriesDataType>().Order(), tags.Order());
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Tag_MapsToItsElementTypeAndBack(SeriesDataType tag, Type type, string label, bool numeric, bool nullable)
    {
        Assert.Equal(type, Series.GetType(tag));
        Assert.True(Series.TryGetType(tag, out var foundType));
        Assert.Equal(type, foundType);

        Assert.Equal(tag, Series.GetDataType(type));
        Assert.True(Series.TryGetDataType(type, out var foundTag));
        Assert.Equal(tag, foundTag);

        Assert.Equal(numeric, Series.IsNumericType(tag));
        Assert.Equal(numeric, Series.IsNumericType(type));

        Assert.Equal(nullable, Series.IsNullableType(tag));
        Assert.Equal(label, Series.GetDataTypeLabel(tag));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Label_MapsBackToItsTag_IgnoringCase(SeriesDataType tag, Type type, string label, bool numeric, bool nullable)
    {
        _ = type;
        _ = numeric;
        _ = nullable;

        Assert.Equal(tag, Series.GetDataType(label));
        ArgumentNullException.ThrowIfNull(label);
        Assert.Equal(tag, Series.GetDataType(label.ToUpperInvariant()));
    }

    [Fact]
    public void GenericHelpers_UseTheTypeArgument()
    {
        Assert.Equal(SeriesDataType.Float64, Series.GetDataType<double>());
        Assert.Equal(SeriesDataType.NaInt32, Series.GetDataType<NaInt<int>>());
        Assert.Equal(SeriesDataType.String, Series.GetDataType<string>());
        Assert.True(Series.IsNumericType<int>());
        Assert.True(Series.IsNumericType<NaFloat<float>>());
        Assert.True(Series.IsNumericType<DateTime64>());
        Assert.False(Series.IsNumericType<string>());
        Assert.False(Series.IsNumericType<DateTime>());
        Assert.False(Series.IsNumericType<NaValue<bool>>());
    }

    [Fact]
    public void UnsupportedElementTypes_HaveNoTag()
    {
        var nativeType = typeof(nint);
        var guidType = typeof(Guid);

        _ = Assert.Throws<ArgumentException>(() => Series.GetDataType(nativeType));
        _ = Assert.Throws<ArgumentException>(() => Series.GetDataType(guidType));
        _ = Assert.Throws<ArgumentException>(() => Series.GetDataType<nint>());
        _ = Assert.Throws<ArgumentException>(() => Series.GetDataType<Guid>());
        _ = Assert.Throws<ArgumentException>(() => Series.IsNumericType(nativeType));
        _ = Assert.Throws<ArgumentException>(() => Series.IsNumericType<Guid>());

        Assert.False(Series.TryGetDataType(typeof(nint), out var tag));
        Assert.Equal(default, tag);
        Assert.False(Series.TryGetDataType(typeof(int?), out _));
        Assert.False(Series.TryGetDataType(typeof(NaValue<Guid>), out _));
    }

    [Fact]
    public void ANullTypeOrLabel_IsReportedUnderItsOwnName()
    {
        Type type = null!;
        string label = null!;

        Assert.Equal("type", Assert.Throws<ArgumentNullException>(() => Series.GetDataType(type)).ParamName);
        Assert.Equal("type", Assert.Throws<ArgumentNullException>(() => Series.TryGetDataType(type, out _)).ParamName);
        Assert.Equal("type", Assert.Throws<ArgumentNullException>(() => Series.IsNumericType(type)).ParamName);
        Assert.Equal("label", Assert.Throws<ArgumentNullException>(() => Series.GetDataType(label)).ParamName);
    }

    [Fact]
    public void UndefinedTagsAndLabels_AreRejected()
    {
        _ = Assert.Throws<ArgumentException>(() => Series.GetType(UndefinedTag));
        Assert.False(Series.TryGetType(UndefinedTag, out var type));
        Assert.Null(type);
        Assert.False(Series.IsNumericType(UndefinedTag));
        _ = Assert.Throws<KeyNotFoundException>(() => Series.GetDataTypeLabel(UndefinedTag));
        _ = Assert.Throws<KeyNotFoundException>(() => Series.GetDataType("float128"));
        _ = Assert.Throws<KeyNotFoundException>(() => Series.GetDataType(string.Empty));
    }

    [Fact]
    public void ASeries_ReportsTheTagsOfItsElementType()
    {
        AssertTags<decimal>(SeriesDataType.Decimal, numeric: true, nullable: false);
        AssertTags<NaValue<decimal>>(SeriesDataType.NaDecimal, numeric: true, nullable: true);
        AssertTags<double>(SeriesDataType.Float64, numeric: true, nullable: false);
        AssertTags<float>(SeriesDataType.Float32, numeric: true, nullable: false);
        AssertTags<Half>(SeriesDataType.Float16, numeric: true, nullable: false);
        AssertTags<long>(SeriesDataType.Int64, numeric: true, nullable: false);
        AssertTags<ulong>(SeriesDataType.UInt64, numeric: true, nullable: false);
        AssertTags<Int128>(SeriesDataType.Int128, numeric: true, nullable: false);
        AssertTags<UInt128>(SeriesDataType.UInt128, numeric: true, nullable: false);
        AssertTags<int>(SeriesDataType.Int32, numeric: true, nullable: false);
        AssertTags<uint>(SeriesDataType.UInt32, numeric: true, nullable: false);
        AssertTags<short>(SeriesDataType.Int16, numeric: true, nullable: false);
        AssertTags<ushort>(SeriesDataType.UInt16, numeric: true, nullable: false);
        AssertTags<sbyte>(SeriesDataType.Int8, numeric: true, nullable: false);
        AssertTags<byte>(SeriesDataType.UInt8, numeric: true, nullable: false);
        AssertTags<DateTime64>(SeriesDataType.DateTime64, numeric: true, nullable: false);
        AssertTags<DateOnly>(SeriesDataType.DateOnly, numeric: false, nullable: false);
        AssertTags<DateTime>(SeriesDataType.DateTime, numeric: false, nullable: false);
        AssertTags<DateTimeOffset>(SeriesDataType.DateTimeOffset, numeric: false, nullable: false);
        AssertTags<bool>(SeriesDataType.Bool, numeric: false, nullable: false);
        AssertTags<char>(SeriesDataType.Char, numeric: false, nullable: false);
        AssertTags<string>(SeriesDataType.String, numeric: false, nullable: false);
        AssertTags<NaFloat<double>>(SeriesDataType.NaFloat64, numeric: true, nullable: true);
        AssertTags<NaFloat<float>>(SeriesDataType.NaFloat32, numeric: true, nullable: true);
        AssertTags<NaFloat<Half>>(SeriesDataType.NaFloat16, numeric: true, nullable: true);
        AssertTags<NaInt<long>>(SeriesDataType.NaInt64, numeric: true, nullable: true);
        AssertTags<NaInt<ulong>>(SeriesDataType.NaUInt64, numeric: true, nullable: true);
        AssertTags<NaInt<Int128>>(SeriesDataType.NaInt128, numeric: true, nullable: true);
        AssertTags<NaInt<UInt128>>(SeriesDataType.NaUInt128, numeric: true, nullable: true);
        AssertTags<NaInt<int>>(SeriesDataType.NaInt32, numeric: true, nullable: true);
        AssertTags<NaInt<uint>>(SeriesDataType.NaUInt32, numeric: true, nullable: true);
        AssertTags<NaInt<short>>(SeriesDataType.NaInt16, numeric: true, nullable: true);
        AssertTags<NaInt<ushort>>(SeriesDataType.NaUInt16, numeric: true, nullable: true);
        AssertTags<NaInt<sbyte>>(SeriesDataType.NaInt8, numeric: true, nullable: true);
        AssertTags<NaInt<byte>>(SeriesDataType.NaUInt8, numeric: true, nullable: true);
        AssertTags<NaInt<DateTime64>>(SeriesDataType.NaDateTime64, numeric: true, nullable: true);
        AssertTags<NaValue<DateOnly>>(SeriesDataType.NaDateOnly, numeric: false, nullable: true);
        AssertTags<NaValue<DateTime>>(SeriesDataType.NaDateTime, numeric: false, nullable: true);
        AssertTags<NaValue<DateTimeOffset>>(SeriesDataType.NaDateTimeOffset, numeric: false, nullable: true);
        AssertTags<NaValue<bool>>(SeriesDataType.NaBool, numeric: false, nullable: true);
        AssertTags<NaValue<char>>(SeriesDataType.NaChar, numeric: false, nullable: true);
        AssertTags<NaValue<string>>(SeriesDataType.NaString, numeric: false, nullable: true);
    }

    private static void AssertTags<T>(SeriesDataType tag, bool numeric, bool nullable)
        where T : IEquatable<T>
    {
        var series = new Series<T>(2);
        var readOnly = new ReadOnlySeries<T>(new T[3]);

        Assert.Equal(tag, series.DataType);
        Assert.Equal(typeof(T), series.ItemType);
        Assert.Equal(numeric, series.IsNumeric);
        Assert.Equal(nullable, series.IsNullable);
        Assert.Equal(2, series.Length);

        Assert.Equal(tag, readOnly.DataType);
        Assert.Equal(typeof(T), readOnly.ItemType);
        Assert.Equal(numeric, readOnly.IsNumeric);
        Assert.Equal(nullable, readOnly.IsNullable);
        Assert.Equal(3, readOnly.Length);

        // The flags on a series agree with the static helpers.
        Assert.Equal(Series.IsNumericType<T>(), series.IsNumeric);
        Assert.Equal(tag, Series.GetDataType<T>());
    }
}
