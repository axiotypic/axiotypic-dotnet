// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>How strictly a local equation must cover the declared parents of its response.</summary>
public enum MechanismMode
{
    /// <summary>Require every parent.</summary>
    Exact,
    /// <summary>Report omissions as advisories. Unexpected inputs still fail.</summary>
    Review,
}
