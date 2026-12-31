// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

/// <summary>
/// How a generated EF Core value converter maps a value type to its store type.
/// </summary>
internal enum StoreMapping
{
    /// <summary>The store type is the underlying type.</summary>
    Underlying,

    /// <summary>The store type is <see cref="string"/>: format and parse with the invariant culture.</summary>
    String,

    /// <summary>Conversions exist between the value type and the store type.</summary>
    Direct,

    /// <summary>Conversions exist between the underlying type and the store type.</summary>
    ViaUnderlying,
}

/// <summary>
/// The value-equatable model of an EF Core value converter to generate, or of the reason it cannot be.
/// </summary>
internal sealed record EfCoreValueConverterSpec
{
    public string ClassName { get; set; } = default!;

    public string SourceHintName { get; set; } = default!;

    public string Namespace { get; set; } = default!;

    public ParentClass? ParentClass { get; set; }

    public string ValueTypeName { get; set; } = default!;

    /// <summary>
    /// The name of the value type without its namespace, for messages. <c>nameof</c> rejects <c>global::</c>.
    /// </summary>
    public string ValueTypeShortName { get; set; } = default!;

    public string StoreTypeName { get; set; } = default!;

    public string UnderlyingTypeName { get; set; } = default!;

    public StoreMapping Mapping { get; set; }

    /// <summary>
    /// <see langword="true"/> to keep every bit of an integer conversion between types of the same
    /// size, rather than checking it for overflow.
    /// </summary>
    public bool Unchecked { get; set; }

    /// <summary>
    /// The reason the converter cannot be generated, or <see langword="null"/> when it can.
    /// </summary>
    public EquatableDiagnostic? Diagnostic { get; set; }
}
