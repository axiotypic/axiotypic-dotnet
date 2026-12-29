// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The margin errors and the smallest fitted count at the end of a sweep.</summary>
internal readonly record struct MarginCheck(double Absolute, double Scaled, int Margin, int Cell, double Smallest);
