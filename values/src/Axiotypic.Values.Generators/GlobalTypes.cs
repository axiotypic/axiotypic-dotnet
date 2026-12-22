// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators;

internal static class GlobalTypes
{
    // System
    public const string Span = "global::System.Span";
    public const string ReadOnlySpan = "global::System.ReadOnlySpan";

    public const string IFormattable = "global::System.IFormattable";
    public const string IParsable = "global::System.IParsable";

    public const string IComparable = "global::System.IComparable";
    public const string IEquatable = "global::System.IEquatable";

    public const string ISpanFormattable = "global::System.ISpanFormattable";
    public const string ISpanParsable = "global::System.ISpanParsable";

    public const string IUtf8SpanFormattable = "global::System.IUtf8SpanFormattable";
    public const string IUtf8SpanParsable = "global::System.IUtf8SpanParsable";

    public const string IFormatProvider = "global::System.IFormatProvider";

    public const string ArgumentOutOfRangeException = "global::System.ArgumentOutOfRangeException";
    public const string NotImplementedException = "global::System.NotImplementedException";
    public const string InvalidOperationException = "global::System.InvalidOperationException";
    public const string FormatException = "global::System.FormatException";

    // System.Collections.Generic
    public const string Comparer = "global::System.Collections.Generic.Comparer";
    public const string EqualityComparer = "global::System.Collections.Generic.EqualityComparer";

    // System.Numerics
    public const string IAdditionOperators = "global::System.Numerics.IAdditionOperators";
    public const string ISubtractionOperators = "global::System.Numerics.ISubtractionOperators";
    public const string IUnaryPlusOperators = "global::System.Numerics.IUnaryPlusOperators";
    public const string IDecrementOperators = "global::System.Numerics.IDecrementOperators";
    public const string IIncrementOperators = "global::System.Numerics.IIncrementOperators";
    public const string IUnaryNegationOperators = "global::System.Numerics.IUnaryNegationOperators";

    // System.Text.Json
    public const string JsonConverterAttribute = "global::System.Text.Json.Serialization.JsonConverter";

    // System.Memory
    public const string MemoryExtensions = "global::System.MemoryExtensions";

    // System.Buffers
    public const string ArrayPool = "global::System.Buffers.ArrayPool";

    // System.Globalization
    public const string CultureInfo = "global::System.Globalization.CultureInfo";

    public const string CultureInfoInvariantCulture = $"{CultureInfo}.InvariantCulture";

    // System.ComponentModel
    public const string TypeConverter = "global::System.ComponentModel.TypeConverter";

    private const string PrimitivesNamespace = "global::Axiotypic.Values.Primitives";
    public const string AsciiString = $"{PrimitivesNamespace}.AsciiString";
    public const string IConvertibleTo = $"{PrimitivesNamespace}.IConvertibleTo";
    public const string ISpanSerializable = $"{PrimitivesNamespace}.ISpanSerializable";
    public const string MemoryThresholds = $"{PrimitivesNamespace}.Runtime.Helpers.MemoryThresholds";
}
