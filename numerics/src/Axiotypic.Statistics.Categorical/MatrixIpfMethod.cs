// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>How a matrix fit adjusts counts to column totals.</summary>
public enum MatrixIpfMethod
{
    /// <summary>Every column has entries zero or one. Each update multiplies the selected counts by one ratio.</summary>
    IndicatorUpdates,
    /// <summary>At least one column needs a scalar solve. Indicator columns still use the ratio update.</summary>
    CoordinateSolve,
}
