// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>What the data checks of a binding found, or that they did not all run.</summary>
public enum BindingStatus
{
    /// <summary>The check did not run, so it says nothing about the data.</summary>
    NotEvaluated,

    /// <summary>The check ran and found no problem.</summary>
    Passed,

    /// <summary>The check found data or an input that rules out the comparison.</summary>
    Failed,

    /// <summary>The check cannot decide, because the comparison does not support part of the specification or its encoding.</summary>
    Unverified,
}
