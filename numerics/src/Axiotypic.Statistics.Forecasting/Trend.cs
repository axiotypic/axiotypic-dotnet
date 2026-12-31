// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>How the level of a series is expected to grow.</summary>
public enum Trend
{
    /// <summary>The level has no slope. It can still move by chance.</summary>
    None,

    /// <summary>The forecast adds the last estimated slope to the level each period.</summary>
    Linear,

    /// <summary>The forecast adds the slope to the level, then keeps a fixed share of the slope for the next period.</summary>
    Damped,
}
