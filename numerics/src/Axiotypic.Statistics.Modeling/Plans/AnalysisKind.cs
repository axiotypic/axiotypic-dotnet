// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Whether an analysis was planned. Only its authors can say, and nothing checks the choice.</summary>
/// <remarks>The time of a file does not show it. A dated registration that someone else keeps is better evidence.</remarks>
public enum AnalysisKind
{
    /// <summary>The plan was fixed before anyone saw an outcome of the study.</summary>
    Planned,

    /// <summary>The plan was chosen or changed after someone saw an outcome of the study, or nobody can say when it was.</summary>
    Exploratory,
}
