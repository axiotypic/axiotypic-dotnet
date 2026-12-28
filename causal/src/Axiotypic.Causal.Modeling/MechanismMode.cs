// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>How a mechanism check treats omitted parents.</summary>
public enum MechanismMode
{
    /// <summary>Require every parent and reject all other inputs.</summary>
    Exact,

    /// <summary>Advise on missing parents and still reject unexpected inputs.</summary>
    Review,
}
