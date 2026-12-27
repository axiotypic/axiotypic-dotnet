// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Marks a <see langword="partial"/> class for source generation of an EF Core value converter
/// between the value type <typeparamref name="TValue"/> and the store type <typeparamref name="TStore"/>.
/// </summary>
/// <remarks>
/// <para>
/// Declare the class in a project that references EF Core and the value generator. The generator
/// supplies the <c>ValueConverter&lt;TValue, TStore&gt;</c> base class, a parameterless constructor,
/// a shared <c>Default</c> instance, and public static <c>ToStore</c> and <c>FromStore</c> methods
/// that EF Core compiled models can call.
/// </para>
/// <list type="bullet">
/// <item>When <typeparamref name="TStore"/> is the underlying type, the converter stores the
/// underlying value and reads it back through the value type's validating conversion.</item>
/// <item>When <typeparamref name="TStore"/> is <see cref="string"/>, the converter formats and
/// parses the value with the invariant culture.</item>
/// <item>Otherwise the converter uses conversions declared between <typeparamref name="TValue"/>
/// and <typeparamref name="TStore"/>, or failing that, numeric conversions between the underlying
/// type and <typeparamref name="TStore"/>. Conversions between signed and unsigned integers of the same
/// width keep every bit. Native integers match only other native integers. Other numeric conversions use
/// a checked context. Converting a fractional value to an integer drops the fraction.</item>
/// </list>
/// </remarks>
/// <typeparam name="TValue">The value type.</typeparam>
/// <typeparam name="TStore">The type stored in the database.</typeparam>
/// <example>
/// <code>
/// [EfCoreValueConverter&lt;Tag, string&gt;]
/// public sealed partial class TagToStringConverter;
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class EfCoreValueConverterAttribute<TValue, TStore> : Attribute
    where TValue : struct;
