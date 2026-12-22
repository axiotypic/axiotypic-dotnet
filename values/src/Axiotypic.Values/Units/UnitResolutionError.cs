// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>The outcome of looking up a well-formed unit code.</summary>
public enum UnitResolutionError
{
    /// <summary>The unit was found.</summary>
    None = 0,

    /// <summary>The catalogue does not contain the code.</summary>
    UnsupportedCode = 1,

    /// <summary>The code is known only for another quantity kind.</summary>
    WrongKind = 2,
}
