// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.FSharp

/// Statistical reductions on arrays with F# units of measure.
[<RequireQualifiedAccess>]
module Measured =
    /// Arithmetic mean using decimal accumulation and division.
    val meanDecimal: values: decimal<'u> array -> decimal<'u>

    /// Arithmetic mean in the input unit.
    val mean: values: float<'u> array -> float<'u>

    /// Median using the mean of the middle pair for an even count.
    val median: values: float<'u> array -> float<'u>

    /// Sample standard deviation in the input unit.
    val standardDeviation: values: float<'u> array -> float<'u>

    /// Sample variance in the square of the input unit.
    val variance: values: float<'u> array -> float<'u^2>

    /// Dimensionless Pearson correlation of two paired arrays.
    val correlation: x: float<'u> array -> y: float<'v> array -> float

    /// Divides by exposure. A zero exposure raises ArgumentException.
    val rate: numerator: float<'u> -> exposure: float<'v> -> float<'u / 'v>
