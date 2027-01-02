// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Model;

internal abstract record ValueTypeSpec
{
    public string ValueTypeName { get; set; } = default!;

    public string SourceHintName { get; set; } = default!;

    public string Namespace { get; set; } = default!;

    public Accessibility Accessibility { get; set; } = Accessibility.Public;

    public ParentClass? ParentClass { get; set; }

    public string ContainedValueTypeName { get; set; } = default!;

    public bool ContainedTypeIsValueType { get; set; } = true;

    /// <summary>
    /// Indicates if a <c>private static string GetString(string s)</c> method should be called from
    /// formatting methods to support interning and/or pooling of strings.
    /// </summary>
    public bool UseGetString { get; set; }

    /// <summary>
    /// Indicates if a <c>private static string GetString(ReadOnlySpan&lt;char&gt; s)</c>
    /// method should be called from formatting methods to support pooling of strings.
    /// </summary>
    public bool UseGetStringSpan { get; set; }

    public bool EmitConstructor { get; set; } = true;

    public bool UseExplicitValidation { get; set; }

    public bool EmitMaxSerializedCharLength => MaxSerializedCharLength > 0;

    public int MaxSerializedCharLength { get; set; }

    // IConvertibleTo<TSelf, T>

    public bool EmitImplicitConversionToContainedTypeMethod { get; set; } = true;

    // AsAsciiString() and implicit conversion to AsciiString

    public bool EmitAsciiStringConversion { get; set; }

    // Default guard

    /// <summary>
    /// Indicates if generated members that read the wrapped value throw for an instance created with
    /// <c>default</c> whose wrapped value <c>IsValidValue</c> rejects.
    /// </summary>
    public bool RejectDefault { get; set; }

    /// <summary>
    /// Indicates if the generated overloads of <c>TryFormat</c> and <c>TryFormatInvariant</c> for characters leave an
    /// uninitialized instance to a user-defined formatter.
    /// </summary>
    public bool TryFormatDefault { get; set; }

    public bool EmitTryGetValue { get; set; }

    /// <summary>
    /// Indicates if the generated declaration has a <c>[TypeConverter]</c> attribute.
    /// </summary>
    public bool EmitTypeConverter { get; set; }

    // JSON

    /// <summary>
    /// The fully qualified JSON converter type to attach, or <see langword="null"/> to attach none.
    /// </summary>
    public string? JsonConverterTypeName { get; set; }

    // IEquatable<TSelf>

    public MemberEmission EqualsMethod { get; set; }

    public bool EmitEqualsObjectMethod { get; set; } = true;

    public bool EmitGetHashCodeMethod { get; set; } = true;

    // Text

    /// <summary>
    /// The overloads without a format or provider that the struct declares for itself, so the generator must not.
    /// </summary>
    public ShortOverloads DeclaredShortOverloads { get; set; }

    /// <summary>
    /// Indicates if generated members write and read the underlying value as <c>yyyy-MM-dd</c> unless the caller gives a
    /// format. Otherwise the underlying type chooses the text.
    /// </summary>
    public bool UseIsoDateText { get; set; }

    //  ISpanFormattable

    public bool EmitToStringFormattableMethod { get; set; } = true;

    public bool EmitToStringOverrideMethod { get; set; } = true;

    public bool EmitTryFormatMethod { get; set; } = true;

    //  ISpanParsable<T>
    public bool EmitParseSpanMethod { get; set; }

    public bool EmitTryParseSpanMethod { get; set; }

    // IParsable<TSelf>
    public bool EmitParseStringMethod { get; set; }

    public bool EmitTryParseStringMethod { get; set; }

    // IUtf8SpanFormattable

    public bool EmitTryFormatUtf8Method { get; set; }

    // IUtf8SpanParsable<T>

    public bool EmitParseUtf8Method { get; set; }

    public bool EmitTryParseUtf8Method { get; set; }
}
