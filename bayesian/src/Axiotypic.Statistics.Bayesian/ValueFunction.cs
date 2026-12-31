// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Calculates the values of a function for <see cref="Functions.Custom"/>.</summary>
/// <remarks>
/// Chains run at the same time and share the function, so it must not change anything outside the call. Every input is
/// finite. A result that is not finite rejects the position.
/// </remarks>
/// <param name="inputs">The current values of each input, in the order of the list.</param>
/// <param name="result">Receives the values. It starts at zero.</param>
/// <param name="workspace">
/// Space for intermediate values, which starts at zero. The <see cref="DerivativeFunction"/> gets the same space with
/// what this function leaves in it.
/// </param>
public delegate void ValueFunction(FunctionInputs inputs, Span<double> result, Span<double> workspace);
