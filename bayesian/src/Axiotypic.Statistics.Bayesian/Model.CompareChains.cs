// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Names the kind of disagreement between the chains of a fit, because each kind needs a different repair.</summary>
    /// <remarks>
    /// Call it when <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> reports a high R-hat. It
    /// reads the draws of the fit and does not sample again. It estimates how probable the region of each chain is, and
    /// compares the log likelihood and the expected value of each observed row. A model that has only
    /// <see cref="AddLogDensity"/> has no rows, so the only reason it can get is <see cref="ChainDisagreement.Stuck"/>.
    /// It keeps one number for each row and draw while it works, so a model with many rows needs time and memory.
    /// <para>
    /// The result never drops or reweights a chain. Chains that agree can still all have missed another answer.
    /// </para>
    /// </remarks>
    /// <param name="source">The posterior draws from this model.</param>
    /// <param name="cancellationToken">Cancels the call between two draws or two rows.</param>
    /// <returns>The name, with the measures and limits that decided it.</returns>
    /// <exception cref="InvalidOperationException">The draws were loaded from a file.</exception>
    /// <exception cref="ArgumentException">The draws do not match this model.</exception>
    /// <exception cref="ArithmeticException">A log likelihood term is not finite.</exception>
    /// <example>
    /// The data settle only the product of <c>a</c> and <c>b</c>. Both can change sign together without any effect on the fit,
    /// so some chains find two positive values and others two negative ones.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// var model = new Model();
    /// var a = model.Parameter("a", new Normal(0, 2));
    /// var b = model.Parameter("b", new Normal(0, 2));
    /// model.Observe("y", new Normal(a * b, 1), [3.8, 4.4, 4.1, 3.6, 4.2, 4.0, 3.9, 4.3]);
    /// var fit = model.Sample(new NutsOptions(2));
    /// var comparison = model.CompareChains(fit);
    /// System.Console.WriteLine(comparison.Disagreement);
    /// System.Console.WriteLine(comparison.Advice);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// let a = model.Parameter("a", Normal(0., 2.))
    /// let b = model.Parameter("b", Normal(0., 2.))
    /// let product = a * b
    /// model.Observe("y", Normal(product, 1.), ReadOnlySpan [| 3.8; 4.4; 4.1; 3.6; 4.2; 4.0; 3.9; 4.3 |])
    /// let fit = model.Sample(NutsOptions 2UL)
    /// let comparison = model.CompareChains fit
    /// printfn "%O" comparison.Disagreement
    /// printfn "%s" comparison.Advice
    /// </code>
    /// </example>
    public ChainComparison CompareChains(Posterior source, CancellationToken cancellationToken = default) =>
        Compile().CompareChains(source, cancellationToken);
}
