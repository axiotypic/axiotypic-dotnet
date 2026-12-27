// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>The representation used to decide membership in a domain.</summary>
public enum DomainKind
{
    /// <summary>An application-defined membership test.</summary>
    Custom = 0,

    /// <summary>A bounded numeric interval.</summary>
    Numeric = 1,

    /// <summary>A finite codebook.</summary>
    Categorical = 2,
}
