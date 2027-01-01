// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class VariableDraws
{
    /// <summary>Estimates the mean of a scalar from its draws and their weights.</summary>
    /// <remarks>
    /// The result is the same as the mean in <see cref="Summary(int, double)"/>, but without the interval and the chain
    /// diagnostics. Check the sampling and any weights before you rely on it. After reweighting, draws with no weight do
    /// not count. An average of <see cref="Draws"/> would ignore the weights.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    /// <example>
    /// Give the values 2 and 6 the weights 0.75 and 0.25. The mean is 0.75 × 2 + 0.25 × 6 = 3, and the plain average is 4.
    /// <code language="csharp">
    /// using System;
    /// using System.Linq;
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// var model = new Model();
    /// model.Parameter("x", new Normal(0, 1));
    /// var prior = model.SamplePrior(2, 1);
    /// var x = prior["x"].Draws();
    /// var batch = prior.Reweight(draw =&gt; draw.Draw == 0 ? Math.Log(3) : 0, smooth: false).BeginUpdate();
    /// batch.Deterministic("value", 2 + 4 * (batch.Fitted("x") - x[0]) / (x[1] - x[0]));
    /// var value = batch.Update()["value"];
    /// double mean = value.Mean();               // 3
    /// double average = value.Draws().Average(); // 4
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// model.Parameter("x", Normal(0., 1.)) |&gt; ignore
    /// let prior = model.SamplePrior(2, 1UL)
    /// let x = prior["x"].Draws()
    /// let weighted = prior.Reweight((fun draw -&gt; if draw.Draw = 0 then log 3. else 0.), smooth = false)
    /// let batch = weighted.BeginUpdate()
    /// batch.Deterministic("value", 2. + 4. * (batch.Fitted "x" - x[0]) / (x[1] - x[0])) |&gt; ignore
    /// let value = batch.Update().["value"]
    /// let mean = value.Mean()                     // 3
    /// let average = value.Draws() |&gt; Array.average // 4
    /// </code>
    /// </example>
    public double Mean() => Mean(OnlyElement());

    /// <summary>Estimates the mean of one element from its draws and their weights.</summary>
    /// <remarks>The result is the same as the mean in <see cref="Summary(int, double)"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    public double Mean(int element) => Moments(Draws(element)).Mean;

    /// <summary>Estimates the standard deviation of a scalar from its draws and their weights.</summary>
    /// <remarks>
    /// The result is the same as the standard deviation in <see cref="Summary(int, double)"/>. Without weights, the sum of
    /// the squared deviations is divided by one less than the number of draws. With weights, the variance is the weighted
    /// mean of the squared deviations, even if the weights are equal. The result is NaN if only one draw counts.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public double StandardDeviation() => StandardDeviation(OnlyElement());

    /// <summary>Estimates the standard deviation of one element from its draws and their weights.</summary>
    /// <remarks>Follows the same rules as <see cref="StandardDeviation()"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    public double StandardDeviation(int element) => Moments(Draws(element)).StandardDeviation;

    /// <summary>Estimates the median of a scalar from its draws and their weights.</summary>
    /// <remarks>
    /// The result is the same as <see cref="Quantile"/> at probability 0.5. For an even number of draws without weights,
    /// it is halfway between the two middle values. With weights, it is the first value at which the cumulative weight
    /// reaches one half, even if the weights are equal.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public double Median() => Median(OnlyElement());

    /// <summary>Estimates the median of one element from its draws and their weights.</summary>
    /// <remarks>Follows the same rules as <see cref="Median()"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    public double Median(int element) => Quantile(0.5, element);

    // The first element of a vector must not pass for an estimate of the whole variable.
    private int OnlyElement() => Length == 1 ? 0 : throw new InvalidOperationException(
        $"'{Name}' has {Length} elements. Give the position of one, or call Summaries() for all of them.");
}
