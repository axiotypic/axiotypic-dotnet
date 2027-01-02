// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>Says why a <see cref="TextDiagnostic"/> reported <see cref="TextDiagnosticCode.UnsupportedFeature"/>.</summary>
public enum UnsupportedFeatureReason
{
    /// <summary>The library does not support the requested OpenType feature tag. Changing fonts cannot help.</summary>
    UnsupportedTag,

    /// <summary>The library supports the tag, but not the requested value. Changing fonts cannot help.</summary>
    UnsupportedValue,

    /// <summary>
    /// The selected face lacks the requested feature for the script of the run and the language of the style. Another
    /// face may have it.
    /// </summary>
    MissingFromFont,
}
