// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What an issue is about, and so what it stops if it blocks.</summary>
public enum IssueScope
{
    /// <summary>The study and the plan. A blocking issue stops the study from being bound, so no method can run.</summary>
    Plan,

    /// <summary>One method. A blocking issue stops that method, and the others can run.</summary>
    Method,

    /// <summary>
    /// The comparison with the run that the study replicates. This blocks no method. With a blocking issue, find out
    /// what it means before you compare the two studies.
    /// </summary>
    Comparison,
}
