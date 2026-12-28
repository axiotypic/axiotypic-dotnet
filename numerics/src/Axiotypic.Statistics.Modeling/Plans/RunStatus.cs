// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>How many methods of a run succeeded.</summary>
public enum RunStatus
{
    /// <summary>No method succeeded.</summary>
    Unsuccessful,

    /// <summary>Some methods succeeded and others did not.</summary>
    Partial,

    /// <summary>Every method of the plan succeeded.</summary>
    Succeeded,
}
