// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Calculates the derivatives of the log density for the inputs of a <see cref="ValueFunction"/>.</summary>
/// <remarks>
/// Suppose that a small change in input x changes result r by dr/dx times as much, and that the log density changes by g
/// times the change in r. Then x changes the log density by g × dr/dx. Add this product to the derivative of x for each
/// result r that depends on x.
/// <para>
/// Chains run at the same time and share the function, so it must not change anything outside the call.
/// </para>
/// </remarks>
/// <param name="inputs">The values of each input, the same as in the call that gave the result.</param>
/// <param name="result">The values that the <see cref="ValueFunction"/> gave.</param>
/// <param name="resultDerivatives">The derivative of the log density with respect to each value of the result.</param>
/// <param name="inputDerivatives">
/// Receives the derivative of the log density with respect to each value of each input. It starts at zero.
/// </param>
/// <param name="workspace">The space of the <see cref="ValueFunction"/>, with the values that it left there.</param>
public delegate void DerivativeFunction(FunctionInputs inputs, ReadOnlySpan<double> result,
    ReadOnlySpan<double> resultDerivatives, InputDerivatives inputDerivatives, Span<double> workspace);
