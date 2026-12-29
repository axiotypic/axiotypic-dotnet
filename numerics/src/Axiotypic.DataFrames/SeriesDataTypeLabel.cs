// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.DataFrames;

/// <summary>
/// Provides labels for the data types supported by <see cref="Series{T}"/>.
/// </summary>
/// <remarks>
/// These string constants are the wire-format labels embedded by the JSON
/// serializers (e.g. <see cref="Serialization.SeriesValuesJsonWriter"/>)
/// and parsed back via <see cref="Series.GetDataType(string)"/>. They form the
/// stable public contract for cross-version series serialization.
/// </remarks>
[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Each label names the type it identifies in JSON.")]
public static class SeriesDataTypeLabel
{
    /// <summary>The label for the <see cref="SeriesDataType.Bool"/> data type.</summary>
    public const string Bool = "bool";
    /// <summary>The label for the <see cref="SeriesDataType.Char"/> data type.</summary>
    public const string Char = "char";
    /// <summary>The label for the <see cref="SeriesDataType.String"/> data type.</summary>
    public const string String = "string";
    /// <summary>The label for the <see cref="SeriesDataType.DateTime"/> data type.</summary>
    public const string DateTime = "datetime";
    /// <summary>The label for the <see cref="SeriesDataType.DateTimeOffset"/> data type.</summary>
    public const string DateTimeOffset = "datetimeoffset";
    /// <summary>The label for the <see cref="SeriesDataType.UInt8"/> data type.</summary>
    public const string UInt8 = "uint8";
    /// <summary>The label for the <see cref="SeriesDataType.DateTime64"/> data type.</summary>
    public const string DateTime64 = "datetime64";
    /// <summary>The label for the <see cref="SeriesDataType.Float64"/> data type.</summary>
    public const string Float64 = "float64";
    /// <summary>The label for the <see cref="SeriesDataType.Float32"/> data type.</summary>
    public const string Float32 = "float32";
    /// <summary>The label for the <see cref="SeriesDataType.Float16"/> data type.</summary>
    public const string Float16 = "float16";
    /// <summary>The label for the <see cref="SeriesDataType.Int32"/> data type.</summary>
    public const string Int32 = "int32";
    /// <summary>The label for the <see cref="SeriesDataType.Int64"/> data type.</summary>
    public const string Int64 = "int64";
    /// <summary>The label for the <see cref="SeriesDataType.Int8"/> data type.</summary>
    public const string Int8 = "int8";
    /// <summary>The label for the <see cref="SeriesDataType.Int16"/> data type.</summary>
    public const string Int16 = "int16";
    /// <summary>The label for the <see cref="SeriesDataType.UInt32"/> data type.</summary>
    public const string UInt32 = "uint32";
    /// <summary>The label for the <see cref="SeriesDataType.UInt64"/> data type.</summary>
    public const string UInt64 = "uint64";
    /// <summary>The label for the <see cref="SeriesDataType.UInt16"/> data type.</summary>
    public const string UInt16 = "uint16";

    /// <summary>The label for the <see cref="SeriesDataType.NaBool"/> data type.</summary>
    public const string NaBool = "na_bool";
    /// <summary>The label for the <see cref="SeriesDataType.NaChar"/> data type.</summary>
    public const string NaChar = "na_char";
    /// <summary>The label for the <see cref="SeriesDataType.NaString"/> data type.</summary>
    public const string NaString = "na_string";
    /// <summary>The label for the <see cref="SeriesDataType.NaDateTime"/> data type.</summary>
    public const string NaDateTime = "na_datetime";
    /// <summary>The label for the <see cref="SeriesDataType.NaDateTimeOffset"/> data type.</summary>
    public const string NaDateTimeOffset = "na_datetimeoffset";
    /// <summary>The label for the <see cref="SeriesDataType.NaUInt8"/> data type.</summary>
    public const string NaUInt8 = "na_uint8";
    /// <summary>The label for the <see cref="SeriesDataType.NaDateTime64"/> data type.</summary>
    public const string NaDateTime64 = "na_datetime64";
    /// <summary>The label for the <see cref="SeriesDataType.NaFloat64"/> data type.</summary>
    public const string NaFloat64 = "na_float64";
    /// <summary>The label for the <see cref="SeriesDataType.NaFloat32"/> data type.</summary>
    public const string NaFloat32 = "na_float32";
    /// <summary>The label for the <see cref="SeriesDataType.NaFloat16"/> data type.</summary>
    public const string NaFloat16 = "na_float16";
    /// <summary>The label for the <see cref="SeriesDataType.NaInt32"/> data type.</summary>
    public const string NaInt32 = "na_int32";
    /// <summary>The label for the <see cref="SeriesDataType.NaInt64"/> data type.</summary>
    public const string NaInt64 = "na_int64";
    /// <summary>The label for the <see cref="SeriesDataType.NaInt8"/> data type.</summary>
    public const string NaInt8 = "na_int8";
    /// <summary>The label for the <see cref="SeriesDataType.NaInt16"/> data type.</summary>
    public const string NaInt16 = "na_int16";
    /// <summary>The label for the <see cref="SeriesDataType.NaUInt32"/> data type.</summary>
    public const string NaUInt32 = "na_uint32";
    /// <summary>The label for the <see cref="SeriesDataType.NaUInt64"/> data type.</summary>
    public const string NaUInt64 = "na_uint64";
    /// <summary>The label for the <see cref="SeriesDataType.NaUInt16"/> data type.</summary>
    public const string NaUInt16 = "na_uint16";

    /// <summary>The label for the <see cref="SeriesDataType.Int128"/> data type. It names the tag; JSON does not carry this type.</summary>
    public const string Int128 = "int128";

    /// <summary>The label for the <see cref="SeriesDataType.UInt128"/> data type. It names the tag; JSON does not carry this type.</summary>
    public const string UInt128 = "uint128";

    /// <summary>The label for the <see cref="SeriesDataType.NaInt128"/> data type. It names the tag; JSON does not carry this type.</summary>
    public const string NaInt128 = "na_int128";

    /// <summary>The label for the <see cref="SeriesDataType.NaUInt128"/> data type. It names the tag; JSON does not carry this type.</summary>
    public const string NaUInt128 = "na_uint128";

    /// <summary>The label for the <see cref="SeriesDataType.Decimal"/> data type.</summary>
    public const string Decimal = "decimal";

    /// <summary>The label for the <see cref="SeriesDataType.NaDecimal"/> data type.</summary>
    public const string NaDecimal = "na_decimal";

    /// <summary>The label for the <see cref="SeriesDataType.DateOnly"/> data type.</summary>
    public const string DateOnly = "date";

    /// <summary>The label for the <see cref="SeriesDataType.NaDateOnly"/> data type.</summary>
    public const string NaDateOnly = "na_date";
}
