// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Base class for attributes that mark a type as a value type for source generation,
/// providing options that control the generated members.
/// </summary>
public abstract class ValueAttribute : Attribute
{
    /// <summary>
    /// A positive value generates a <see cref="ISpanSerializable{TSelf}.MaxSerializedCharLength"/>
    /// property that returns this value. Otherwise, the struct must supply the property.
    /// </summary>
    public int MaxSerializedCharLength { get; set; }

    /// <summary>
    /// Defines whether to emit a method for implicit conversion to the inner value type. Defaults to <see langword="true"/>.
    /// </summary>
    /// <remarks>
    /// Set this to <see langword="false"/> to require a cast. With <see cref="RejectDefault"/> enabled, either
    /// conversion throws for an uninitialized value. Use <c>TryGetValue(out var value)</c> to test before reading.
    /// </remarks>
    public bool ImplicitDowncast { get; set; } = true;

    /// <summary>
    /// Defines whether to emit an <c>AsAsciiString()</c> method and an implicit conversion to
    /// <c>Axiotypic.AsciiString</c> that return the inner value. The inner value type must convert to
    /// <c>AsciiString</c>, as <c>Axiotypic.Values.Identifier</c> does. When the inner type is already
    /// <c>AsciiString</c>, <see cref="ImplicitDowncast"/> controls that conversion. Defaults to <see langword="false"/>.
    /// </summary>
    public bool AsciiStringConversion { get; set; }

    /// <summary>
    /// Defines whether generated members refuse an instance created with <see langword="default"/>.
    /// Defaults to <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// Set it on a type whose <c>IsValidValue</c> rejects the default underlying value, so that an
    /// uninitialized instance cannot be written out. Generated conversions to the underlying value,
    /// formatting, <c>AsAsciiString()</c> and arithmetic then throw <see cref="InvalidOperationException"/>
    /// for an instance that holds the default underlying value when <c>IsValidValue</c> rejects it. A type
    /// that wraps a reference type throws whenever its field is <see langword="null"/>, without calling
    /// <c>IsValidValue</c>. The generated <c>TryGetValue</c> method returns <see langword="false"/> and
    /// sets its output to <see langword="default"/> in these cases. A valid default such as a count of zero
    /// returns <see langword="true"/>. Equality, hashing and comparison still work. Members you write yourself
    /// are not guarded, but the converter that <see cref="Json"/> attaches checks the instance before it calls your
    /// formatter. Set <see cref="TryFormatDefault"/> to write your own text for an uninitialized instance.
    /// </remarks>
    public bool RejectDefault { get; set; }

    /// <summary>
    /// Defines whether the generated overloads <c>TryFormat(Span&lt;char&gt;, out int)</c> and
    /// <c>TryFormatInvariant</c> pass an uninitialized instance to the <c>TryFormat</c> method that you write,
    /// instead of throwing. Defaults to <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// Set it with <see cref="RejectDefault"/> on a type whose own
    /// <see cref="ISpanFormattable.TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> writes text
    /// such as <c>&lt;uninitialized&gt;</c> for <see langword="default"/>. That method can call <c>TryGetValue</c> to
    /// test the instance. Generated <c>ToString</c> methods, UTF-8 formatting, conversions to the underlying value and
    /// the converter that <see cref="Json"/> attaches still throw. The setting has no effect without
    /// <see cref="RejectDefault"/>, or if the generator writes <c>TryFormat</c>.
    /// </remarks>
    public bool TryFormatDefault { get; set; }

    /// <summary>
    /// Defines which JSON converter the generator attaches to the type. Defaults to
    /// <see cref="ValueJson.None"/>, which attaches none.
    /// </summary>
    /// <remarks>
    /// The generated <c>[JsonConverter]</c> names one of the converters in
    /// <c>Axiotypic.Values.Text.Json.Serialization</c>, preserving the JSON form of the same
    /// attribute written by hand. System.Text.Json source generation cannot see
    /// an attribute added by another generator, so declare the attribute by hand on a type that a
    /// <c>JsonSerializerContext</c> in the same project serializes.
    /// </remarks>
    public ValueJson Json { get; set; }
}
