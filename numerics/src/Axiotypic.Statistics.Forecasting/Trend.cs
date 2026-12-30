// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>How the level of a series is expected to grow.</summary>
public enum Trend
{
    /// <summary>The level has no slope. It can still move by chance.</summary>
    None,

    /// <summary>The level moves by its slope each period, and the forecast keeps the last slope.</summary>
    Linear,

    /// <summary>The level moves by its slope each period, and the slope shrinks by a fixed share each time.</summary>
    Damped,
}
