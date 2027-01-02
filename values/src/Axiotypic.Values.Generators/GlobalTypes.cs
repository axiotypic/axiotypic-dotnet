// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators;

internal static class GlobalTypes
{
    // System
    public const string Span = "global::System.Span";
    public const string ReadOnlySpan = "global::System.ReadOnlySpan";

    public const string DateOnly = "global::System.DateOnly";

    public const string IFormattable = "global::System.IFormattable";
    public const string IParsable = "global::System.IParsable";

    public const string ISpanFormattable = "global::System.ISpanFormattable";
    public const string ISpanParsable = "global::System.ISpanParsable";

    public const string IUtf8SpanFormattable = "global::System.IUtf8SpanFormattable";

    public const string IFormatProvider = "global::System.IFormatProvider";

    public const string ArgumentOutOfRangeException = "global::System.ArgumentOutOfRangeException";
    public const string Exception = "global::System.Exception";
    public const string InvalidOperationException = "global::System.InvalidOperationException";
    public const string FormatException = "global::System.FormatException";

    // System.Diagnostics.CodeAnalysis
    public const string NotNullWhen = "global::System.Diagnostics.CodeAnalysis.NotNullWhen";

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
    public const string DateTimeStyles = "global::System.Globalization.DateTimeStyles";

    // System.ComponentModel
    public const string TypeConverter = "global::System.ComponentModel.TypeConverter";

    private const string CoreNamespace = "global::Axiotypic";
    public const string AsciiString = $"{CoreNamespace}.AsciiString";
    public const string CharSequence = $"{CoreNamespace}.CharSequence";
    public const string IConvertibleTo = $"{CoreNamespace}.IConvertibleTo";
    public const string ISpanSerializable = $"{CoreNamespace}.ISpanSerializable";
    public const string MemoryThresholds = $"{CoreNamespace}.Runtime.Helpers.MemoryThresholds";
}
