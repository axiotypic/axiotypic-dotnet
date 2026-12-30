// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The data of one simulated study, with the true effect that they were made from.</summary>
/// <typeparam name="TData">The type of the data.</typeparam>
/// <param name="Data">What the analysis gets.</param>
/// <param name="Truth">The true effect, in the units of the data. The analysis does not get it, but a goal can use it later.</param>
public readonly record struct SimulatedStudy<TData>(TData Data, double Truth);
