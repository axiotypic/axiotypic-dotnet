// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.FSharp

/// <summary>Computes statistics and rates while tracking F# units of measure.</summary>
/// <remarks>
/// Open <c>Axiotypic.Statistics.FSharp</c> and call functions by their qualified names, such as
/// <c>Measured.mean</c>. For times of type <c>float&lt;s&gt;</c>, the compiler infers a variance of type
/// <c>float&lt;s^2&gt;</c>. The functions leave the input arrays unchanged.
/// </remarks>
[<RequireQualifiedAccess>]
module Measured =
    /// <summary>Computes the arithmetic mean using decimal arithmetic.</summary>
    /// <param name="values">One or more decimal measurements in the same unit.</param>
    /// <returns>The sum divided by the count, in the original unit.</returns>
    /// <remarks>
    /// The function adds the values in order. The running sum can overflow even when the mean would fit.
    /// Division can round, for example when the exact mean is one third.
    /// </remarks>
    /// <exception cref="T:System.ArgumentNullException">The array is null.</exception>
    /// <exception cref="T:Axiotypic.Numerics.EmptySequenceException">The array is empty.</exception>
    /// <exception cref="T:System.OverflowException">A partial sum exceeds the range of decimal.</exception>
    /// <example>
    /// <code language="fsharp">
    /// open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
    /// open Axiotypic.Statistics.FSharp
    ///
    /// let average = Measured.meanDecimal [| 1.01M&lt;s&gt;; 1.02M&lt;s&gt; |] // 1.015M&lt;s&gt;
    /// </code>
    /// </example>
    val meanDecimal: values: decimal<'u> array -> decimal<'u>

    /// <summary>Computes the arithmetic mean, giving each measurement equal weight.</summary>
    /// <param name="values">One or more floating-point measurements in the same unit.</param>
    /// <returns>The sum divided by the count, in the original unit.</returns>
    /// <remarks>
    /// One extreme value can shift the mean considerably. Finite inputs give a finite mean even if the
    /// sum would overflow. A NaN or a mixture of positive and negative infinities gives NaN.
    /// </remarks>
    /// <exception cref="T:System.ArgumentNullException">The array is null.</exception>
    /// <exception cref="T:Axiotypic.Numerics.EmptySequenceException">The array is empty.</exception>
    /// <example>
    /// <code language="fsharp">
    /// open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
    /// open Axiotypic.Statistics.FSharp
    ///
    /// let average = [| 2.0&lt;s&gt;; 3.0&lt;s&gt;; 4.0&lt;s&gt;; 11.0&lt;s&gt; |] |&gt; Measured.mean // 5.0&lt;s&gt;
    /// </code>
    /// </example>
    val mean: values: float<'u> array -> float<'u>

    /// <summary>Finds the median without changing the order of the input.</summary>
    /// <param name="values">One or more measurements in the same unit, in any order.</param>
    /// <returns>The middle value in sorted order, or the mean of the two middle values for an even count.</returns>
    /// <remarks>
    /// The median keeps the original unit. The calculation finds the middle positions in a temporary copy.
    /// The result is NaN if any value is NaN or if the two middle values are negative and positive infinity.
    /// </remarks>
    /// <exception cref="T:System.ArgumentNullException">The array is null.</exception>
    /// <exception cref="T:Axiotypic.Numerics.EmptySequenceException">The array is empty.</exception>
    /// <example>
    /// <code language="fsharp">
    /// open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
    /// open Axiotypic.Statistics.FSharp
    ///
    /// let waits = [| 11.0&lt;s&gt;; 2.0&lt;s&gt;; 4.0&lt;s&gt;; 3.0&lt;s&gt; |]
    /// let middle = Measured.median waits // 3.5&lt;s&gt;, halfway between 3 and 4 seconds
    /// </code>
    /// </example>
    val median: values: float<'u> array -> float<'u>

    /// <summary>Computes the sample standard deviation, a measure of spread around the mean.</summary>
    /// <param name="values">At least two measurements in the same unit.</param>
    /// <returns>The square root of the sample variance, in the original unit.</returns>
    /// <remarks>
    /// Divide the sum of squared differences from the mean by one less than the sample size, then take the
    /// square root. The result can be finite even when the sample variance is too large to fit in a float.
    /// Equal finite values give zero. Any NaN or infinity gives NaN.
    /// </remarks>
    /// <exception cref="T:System.ArgumentNullException">The array is null.</exception>
    /// <exception cref="T:Axiotypic.Numerics.NumericsArgumentException">There are fewer than two values.</exception>
    /// <example>
    /// <code language="fsharp">
    /// open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
    /// open Axiotypic.Statistics.FSharp
    ///
    /// let times = [| 2.0&lt;s&gt;; 4.0&lt;s&gt;; 6.0&lt;s&gt; |]
    /// let spread: float&lt;s&gt; = Measured.standardDeviation times // 2.0&lt;s&gt;
    /// </code>
    /// </example>
    val standardDeviation: values: float<'u> array -> float<'u>

    /// <summary>Computes the sample variance, a measure of spread in squared units.</summary>
    /// <param name="values">At least two measurements in the same unit.</param>
    /// <returns>For input of type <c>float&lt;'u&gt;</c> array, a variance of type <c>float&lt;'u^2&gt;</c>.</returns>
    /// <remarks>
    /// Subtract the sample mean from each of the n values, square the differences, then divide their sum by
    /// <c>n - 1</c>. Squaring prevents positive and negative differences from canceling. For measurements in
    /// seconds, the result is in seconds squared. Any NaN or infinity gives NaN.
    /// </remarks>
    /// <exception cref="T:System.ArgumentNullException">The array is null.</exception>
    /// <exception cref="T:Axiotypic.Numerics.NumericsArgumentException">There are fewer than two values.</exception>
    /// <example>
    /// <code language="fsharp">
    /// open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
    /// open Axiotypic.Statistics.FSharp
    ///
    /// let times = [| 2.0&lt;s&gt;; 4.0&lt;s&gt;; 6.0&lt;s&gt; |]
    /// let variance: float&lt;s^2&gt; = Measured.variance times // (4 + 0 + 4) / 2 = 4 seconds squared
    /// </code>
    /// </example>
    val variance: values: float<'u> array -> float<'u^2>

    /// <summary>Computes Pearson's correlation, a measure of how closely the pairs follow a straight line.</summary>
    /// <param name="x">The first measurement for each of at least two observations.</param>
    /// <param name="y">The second measurement for each observation, in the same order. Its unit can differ.</param>
    /// <returns>A unitless number from −1 to 1, or NaN if the correlation is undefined.</returns>
    /// <remarks>
    /// Values near 1 indicate a rising straight line and values near −1 a falling line. A value near zero
    /// can hide a curved relationship. The result is NaN if either array is constant or contains a NaN or infinity.
    /// </remarks>
    /// <exception cref="T:System.ArgumentNullException">Either array is null.</exception>
    /// <exception cref="T:Axiotypic.Numerics.NumericsArgumentException">
    /// The arrays have different lengths or contain fewer than two pairs.
    /// </exception>
    /// <example>
    /// <code language="fsharp">
    /// open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
    /// open Axiotypic.Statistics.FSharp
    ///
    /// let elapsed = [| 1.0&lt;s&gt;; 2.0&lt;s&gt;; 3.0&lt;s&gt; |]
    /// let remaining = [| 6.0&lt;m&gt;; 4.0&lt;m&gt;; 2.0&lt;m&gt; |]
    /// let r: float = Measured.correlation elapsed remaining // -1.0
    /// </code>
    /// </example>
    val correlation: x: float<'u> array -> y: float<'v> array -> float

    /// <summary>Calculates a rate, such as speed, by dividing an amount by its exposure.</summary>
    /// <param name="numerator">The amount measured, such as a distance traveled.</param>
    /// <param name="exposure">The quantity over which the amount was measured, such as elapsed time.</param>
    /// <returns>The amount per unit of exposure. Meters divided by seconds give meters per second.</returns>
    /// <remarks>
    /// Equal units cancel. Negative exposures are allowed. With a nonzero exposure, a NaN in either argument
    /// gives NaN.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">The exposure is positive or negative zero.</exception>
    /// <example>
    /// <code language="fsharp">
    /// open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
    /// open Axiotypic.Statistics.FSharp
    ///
    /// let speed: float&lt;m / s&gt; = Measured.rate 100.0&lt;m&gt; 20.0&lt;s&gt; // 5.0&lt;m / s&gt;
    /// </code>
    /// </example>
    val rate: numerator: float<'u> -> exposure: float<'v> -> float<'u / 'v>
