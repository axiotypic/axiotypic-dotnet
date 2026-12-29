// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>How to treat a group intercept when predicting for a population cell.</summary>
public enum PopulationGroup
{
    /// <summary>Use the fitted linear predictor for the profile as it stands.</summary>
    Fitted,

    /// <summary>Add one fresh intercept, shared by all cells that refer to the new group.</summary>
    NewGroup,

    /// <summary>Average the probability over the distribution of fresh intercepts.</summary>
    AverageOverGroups,
}
