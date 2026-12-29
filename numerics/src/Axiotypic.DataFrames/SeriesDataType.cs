// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Identifies the type of data stored in a <see cref="Series{T}"/> or <see cref="ReadOnlySeries{T}"/>.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<SeriesDataType>))]
public enum SeriesDataType : byte
{
    /// <summary>64-bit IEEE 754 floating-point (<see cref="double"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Float64)]
    Float64,
    /// <summary>32-bit IEEE 754 floating-point (<see cref="float"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Float32)]
    Float32,
    /// <summary>16-bit IEEE 754 floating-point (<see cref="Half"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Float16)]
    Float16,
    /// <summary>64-bit signed integer (<see cref="long"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Int64)]
    Int64,
    /// <summary>64-bit unsigned integer (<see cref="ulong"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.UInt64)]
    UInt64,
    /// <summary>32-bit signed integer (<see cref="int"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Int32)]
    Int32,
    /// <summary>32-bit unsigned integer (<see cref="uint"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.UInt32)]
    UInt32,
    /// <summary>16-bit signed integer (<see cref="short"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Int16)]
    Int16,
    /// <summary>16-bit unsigned integer (<see cref="ushort"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.UInt16)]
    UInt16,
    /// <summary>8-bit signed integer (<see cref="sbyte"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Int8)]
    Int8,
    /// <summary>8-bit unsigned integer (<see cref="byte"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.UInt8)]
    UInt8,
    /// <summary>Compact 64-bit datetime (<see cref="DateTime64"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.DateTime64)]
    DateTime64,
    /// <summary>.NET <see cref="System.DateTime"/> (100-ns ticks since 0001-01-01).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.DateTime)]
    DateTime,
    /// <summary>.NET <see cref="System.DateTimeOffset"/>.</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.DateTimeOffset)]
    DateTimeOffset,
    /// <summary>Boolean (<see cref="bool"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Bool)]
    Bool,
    /// <summary>UTF-16 character (<see cref="char"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Char)]
    Char,
    /// <summary>String (<see cref="string"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.String)]
    String,

    /// <summary>NA-aware 64-bit float (<see cref="NaFloat{T}"/> over <see cref="double"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaFloat64)]
    NaFloat64,
    /// <summary>NA-aware 32-bit float (<see cref="NaFloat{T}"/> over <see cref="float"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaFloat32)]
    NaFloat32,
    /// <summary>NA-aware 16-bit float (<see cref="NaFloat{T}"/> over <see cref="Half"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaFloat16)]
    NaFloat16,
    /// <summary>NA-aware 64-bit signed integer (<see cref="NaInt{T}"/> over <see cref="long"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaInt64)]
    NaInt64,
    /// <summary>NA-aware 64-bit unsigned integer (<see cref="NaInt{T}"/> over <see cref="ulong"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaUInt64)]
    NaUInt64,
    /// <summary>NA-aware 32-bit signed integer (<see cref="NaInt{T}"/> over <see cref="int"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaInt32)]
    NaInt32,
    /// <summary>NA-aware 32-bit unsigned integer (<see cref="NaInt{T}"/> over <see cref="uint"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaUInt32)]
    NaUInt32,
    /// <summary>NA-aware 16-bit signed integer (<see cref="NaInt{T}"/> over <see cref="short"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaInt16)]
    NaInt16,
    /// <summary>NA-aware 16-bit unsigned integer (<see cref="NaInt{T}"/> over <see cref="ushort"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaUInt16)]
    NaUInt16,
    /// <summary>NA-aware 8-bit signed integer (<see cref="NaInt{T}"/> over <see cref="sbyte"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaInt8)]
    NaInt8,
    /// <summary>NA-aware 8-bit unsigned integer (<see cref="NaInt{T}"/> over <see cref="byte"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaUInt8)]
    NaUInt8,
    /// <summary>NA-aware compact 64-bit datetime (<see cref="NaInt{T}"/> over <see cref="DateTime64"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaDateTime64)]
    NaDateTime64,
    /// <summary>NA-aware <see cref="System.DateTime"/> (<see cref="NaValue{T}"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaDateTime)]
    NaDateTime,
    /// <summary>NA-aware <see cref="System.DateTimeOffset"/> (<see cref="NaValue{T}"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaDateTimeOffset)]
    NaDateTimeOffset,
    /// <summary>NA-aware boolean (<see cref="NaValue{T}"/> over <see cref="bool"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaBool)]
    NaBool,
    /// <summary>NA-aware UTF-16 character (<see cref="NaValue{T}"/> over <see cref="char"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaChar)]
    NaChar,
    /// <summary>NA-aware string (<see cref="NaValue{T}"/> over <see cref="string"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaString)]
    NaString,
    /// <summary>128-bit signed integer (<see cref="System.Int128"/>). A series of it cannot be written to or read from JSON.</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Int128)]
    Int128,
    /// <summary>128-bit unsigned integer (<see cref="System.UInt128"/>). A series of it cannot be written to or read from JSON.</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.UInt128)]
    UInt128,
    /// <summary>NA-aware 128-bit signed integer (<see cref="NaInt{T}"/> over <see cref="System.Int128"/>). A series of it cannot be written to or read from JSON.</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaInt128)]
    NaInt128,
    /// <summary>NA-aware 128-bit unsigned integer (<see cref="NaInt{T}"/> over <see cref="System.UInt128"/>). A series of it cannot be written to or read from JSON.</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaUInt128)]
    NaUInt128,
    /// <summary>Base-10 decimal number (<see cref="decimal"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.Decimal)]
    Decimal,
    /// <summary>NA-aware decimal number (<see cref="NaValue{T}"/> over <see cref="decimal"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaDecimal)]
    NaDecimal,
    /// <summary>A calendar date without a time or time zone (<see cref="System.DateOnly"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.DateOnly)]
    DateOnly,
    /// <summary>A calendar date or NA (<see cref="NaValue{T}"/> over <see cref="System.DateOnly"/>).</summary>
    [JsonStringEnumMemberName(SeriesDataTypeLabel.NaDateOnly)]
    NaDateOnly,
}
