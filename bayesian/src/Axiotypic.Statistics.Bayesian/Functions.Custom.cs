// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public static partial class Functions
{
    /// <summary>Calls a function of yours that gives its values and their derivatives, such as the solution of an equation.</summary>
    /// <remarks>
    /// Use this for a calculation that other expressions cannot describe, for example one with a loop. The model calls each
    /// function once for a gradient, on the thread of the chain. A calculation outside the density, such as a prediction,
    /// calls only the first.
    /// <para>
    /// Check the derivative with <see cref="Model.CheckDerivatives"/> before you trust a fit. The model cannot tell that a
    /// derivative is wrong. The sampler then moves in poor directions, and the draws can miss part of the distribution.
    /// </para>
    /// <para>
    /// The functions must give the same results for the same inputs, and must not share changing state, because chains run
    /// at the same time. Use the workspace instead. If a value is not finite, or a derivative for an input that depends on a
    /// parameter, the sampler rejects the position. An exception stops the calculation. If a chain is running, it arrives
    /// inside an <see cref="AggregateException"/>.
    /// </para>
    /// </remarks>
    /// <param name="name">A name for messages and for <see cref="Model.CheckDerivatives"/>. Several calls can share it.</param>
    /// <param name="inputs">
    /// One or more expressions, which can have different lengths. The method copies the array. Read fixed data from the
    /// functions themselves instead, because they need no derivative.
    /// </param>
    /// <param name="length">The number of values in the result.</param>
    /// <param name="values">Calculates the values.</param>
    /// <param name="derivatives">Adds the derivative of the log density with respect to each input.</param>
    /// <param name="workspaceLength">The number of values that the functions need to store during a call.</param>
    /// <returns>An expression for the result, without element names or groups.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank, there are no inputs, one is null or they belong to different models.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive, or the workspace length is negative.</exception>
    /// <exception cref="OverflowException">The combined length of the inputs exceeds <see cref="int.MaxValue"/>.</exception>
    /// <example>
    /// The cube root x of a value v solves x³ = v. A small change in v changes the root by 1 / (3x²) times as much.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// var model = new Model();
    /// var volume = model.Parameter("volume", new Uniform(1, 27));
    /// var side = Functions.Custom("cube root", [volume], 1,
    ///     (inputs, result, _) =&gt; result[0] = System.Math.Cbrt(inputs[0][0]),
    ///     (_, result, slope, derivatives, _) =&gt; derivatives[0][0] += slope[0] / (3 * result[0] * result[0]));
    /// model.Observe("side", new Normal(side, 0.1), [2.1, 1.9]);
    /// System.Console.WriteLine(model.CheckDerivatives(20, seed: 1).Passed); // True
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// let volume = model.Parameter("volume", Uniform(1., 27.))
    /// let side =
    ///     Functions.Custom(
    ///         "cube root", [| volume |], 1,
    ///         (fun inputs result _ -&gt; result[0] &lt;- Math.Cbrt(inputs[0][0])),
    ///         (fun _ result slope derivatives _ -&gt;
    ///             let own = derivatives[0]
    ///             own[0] &lt;- own[0] + slope[0] / (3. * result[0] * result[0])))
    /// model.Observe("side", Normal(side, 0.1), ReadOnlySpan [| 2.1; 1.9 |])
    /// printfn "%b" (model.CheckDerivatives(20, 1UL).Passed) // true
    /// </code>
    /// </example>
    public static Expr Custom(string name, Expr[] inputs, int length, ValueFunction values, DerivativeFunction derivatives,
        int workspaceLength = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var copy = CustomDistribution.Copy(inputs);
        if (copy.Length == 0)
        {
            throw new ArgumentException("Supply at least one input.", nameof(inputs));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(derivatives);
        ArgumentOutOfRangeException.ThrowIfNegative(workspaceLength);
        var joined = Concat(copy);
        return new Expr(Operation.Custom, length, joined)
        {
            Function = new CustomFunctionNode(name, Array.ConvertAll(copy, input => input.Unnamed), workspaceLength,
                values, derivatives),
        };
    }
}
