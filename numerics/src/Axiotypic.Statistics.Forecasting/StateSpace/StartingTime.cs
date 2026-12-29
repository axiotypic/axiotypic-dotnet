// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>Which period the starting state of a <see cref="KalmanFilter"/> describes.</summary>
/// <remarks>
/// Books and programs differ, and a wrong choice moves the state once too often or once too few. The results can still
/// look reasonable.
/// </remarks>
public enum StartingTime
{
    /// <summary>
    /// The first period, before its readings. The filter does not use the transition of that period.
    /// </summary>
    FirstPeriod,
    /// <summary>
    /// The period before the first. The filter uses the transition of the first period before its readings.
    /// </summary>
    PeriodBefore,
}
