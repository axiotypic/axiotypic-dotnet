// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>A part of an <see cref="AnalysisPlan"/> that can differ from the same part of another plan.</summary>
public enum PlanPart
{
    /// <summary>The name of the plan.</summary>
    Id,

    /// <summary>The columns of successes and trials.</summary>
    Response,

    /// <summary>Whether the formula has an intercept.</summary>
    Intercept,

    /// <summary>One input of the formula, such as its center or its levels.</summary>
    Input,

    /// <summary>One main effect or interaction of the formula.</summary>
    Term,

    /// <summary>The unit of one numeric input.</summary>
    Unit,

    /// <summary>The rule for what each study must supply.</summary>
    Sample,

    /// <summary>One estimand, such as a value in one of its profiles.</summary>
    Estimand,

    /// <summary>One method, such as one of its settings.</summary>
    Method,

    /// <summary>The reference population, its prediction or its extrapolation policy.</summary>
    Population,
}
