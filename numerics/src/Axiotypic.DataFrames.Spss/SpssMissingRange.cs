// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

/// <summary>A range of numbers that a file declares as missing. Both ends are in the range. For a date column, the numbers
/// count the seconds from the start of 14 October 1582.</summary>
/// <param name="Low">The lowest number, or negative infinity.</param>
/// <param name="High">The highest number, or positive infinity.</param>
public readonly record struct SpssMissingRange(double Low, double High);
