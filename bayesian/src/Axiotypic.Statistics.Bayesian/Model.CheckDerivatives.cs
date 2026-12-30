// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Compares the derivatives of each <see cref="Functions.Custom"/> function with finite differences.</summary>
    /// <remarks>
    /// The check draws positions from the prior. At each one it changes every value of every input a little and divides the
    /// change in the result by the change in the input. It compares this with the derivative that the function supplies. It
    /// finds a wrong sign, an input that has no derivative and a function that does not multiply by the derivative of the
    /// density. If the result has several values, it also finds a function that does not add up their terms. It cannot find a
    /// mistake that occurs only at positions that it did not draw, so also use a few values that you know.
    /// <para>
    /// A derivative can differ by one part in 10,000, or by more if the finite differences are less accurate than that. A
    /// position does not count if they cannot even show the sign, as when rounding a large result hides its changes. The
    /// check leaves out inputs that do not depend on a parameter, because the model never uses their derivatives. It calls
    /// the values about 16 times for each value of an input at each position, so use a small number of positions if a
    /// function is slow or its inputs are long.
    /// </para>
    /// <para>
    /// The check needs a prior that it can draw from for every parameter. If a model has a <see cref="FreeParameter"/>, put
    /// the function in a small model of its own.
    /// </para>
    /// </remarks>
    /// <param name="positions">The number of positions to draw from the prior.</param>
    /// <param name="seed">The seed of the positions. <see cref="SamplePrior"/> gives the same ones for the same seed.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The largest difference for each input. Read <see cref="DerivativeCheck.Passed"/> first.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number of positions is less than one.</exception>
    /// <exception cref="InvalidOperationException">
    /// No custom function depends on a parameter, or a parameter lacks a prior or draw function.
    /// </exception>
    /// <example>
    /// The derivative of x² is 2x. This function has the wrong sign.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// var model = new Model();
    /// var x = model.Parameter("x", new Normal(0, 1));
    /// model.Deterministic("square", Functions.Custom("square", [x], 1,
    ///     (inputs, result, _) =&gt; result[0] = inputs[0][0] * inputs[0][0],
    ///     (inputs, _, slope, derivatives, _) =&gt; derivatives[0][0] -= 2 * inputs[0][0] * slope[0]));
    /// var check = model.CheckDerivatives(20, seed: 1);
    /// System.Console.WriteLine(check.Passed); // False
    /// System.Console.WriteLine(check);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// let x = model.Parameter("x", Normal(0., 1.))
    /// let square =
    ///     Functions.Custom(
    ///         "square", [| x |], 1,
    ///         (fun inputs result _ -&gt; result[0] &lt;- inputs[0][0] * inputs[0][0]),
    ///         (fun inputs _ slope derivatives _ -&gt;
    ///             let own = derivatives[0]
    ///             own[0] &lt;- own[0] - 2. * inputs[0][0] * slope[0]))
    /// model.Deterministic("square", square)
    /// let check = model.CheckDerivatives(20, 1UL)
    /// printfn "%b" check.Passed // false
    /// printfn $"{check}"
    /// </code>
    /// </example>
    public DerivativeCheck CheckDerivatives(int positions, ulong seed, CancellationToken cancellationToken = default)
        => Compile().CheckDerivatives(positions, seed, cancellationToken);
}
