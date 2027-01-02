// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Fits the model. While a fit fails its checks, it fits again with one change that suits the warnings.</summary>
    /// <remarks>
    /// <para>
    /// The first fit is the one that <see cref="Sample(NutsOptions, IReadOnlyList{double[]}, CancellationToken)"/> gives. A change
    /// can be the form in which the sampler moves values that have an estimated scale, or a setting of the sampler. The model never
    /// changes. Every fit has the same seed, so no fit passes because of another seed alone.
    /// </para>
    /// <para>
    /// The series stops at the first fit that passes, at a limit of the policy, or when no change is left that suits the warnings. The
    /// last two are normal results. They mean that you need to look at the model. If a chain of an earlier fit found a region that the
    /// passing fit never reached, the series does not count as a pass.
    /// </para>
    /// <para>
    /// The sampler can use another form only for a declaration whose prior has an estimated location or scale. These are
    /// <c>Parameter</c>, <c>ParameterBy</c> and <c>Coefficients</c> with a <see cref="Normal"/> or <see cref="StudentT"/> prior,
    /// <c>GroupEffects</c>, <c>ZeroSumEffects</c> and <c>ZeroSumTable</c>. It cannot do this for an expression that you
    /// write yourself, such as <c>mean + scale * z</c>.
    /// </para>
    /// </remarks>
    /// <param name="options">The seed, number of chains and settings of the first fit. Use at least two chains.</param>
    /// <param name="policy">What may change, and how much work to allow. Null allows every change within the default limits.</param>
    /// <param name="cancellationToken">Cancels the series without a result.</param>
    /// <returns>The fit that passed, or the one that came closest, with a record of every fit.</returns>
    /// <exception cref="ArgumentNullException">The options are null, or the policy has no checks.</exception>
    /// <exception cref="ArgumentException">
    /// The settings or the policy are invalid, there is only one chain, or a chain of the first fit finds no valid start.
    /// </exception>
    /// <exception cref="ArithmeticException">A named calculation gives a nonfinite result on a retained draw.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the series.</exception>
    /// <exception cref="InvalidOperationException">The graph cannot compile or the density leaves an element of a
    /// <see cref="FreeParameter"/> unused in direct gathers.</exception>
#pragma warning disable RS0026 // The other overload requires starting values, so no call fits both.
    public RepairedFit SampleWithRepairs(NutsOptions options, RepairPolicy? policy = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
        => Compile().SampleWithRepairs(options, policy, cancellationToken);

    /// <summary>Fits the model with chains that start at your values, and fits again while a fit fails its checks.</summary>
    /// <remarks>
    /// Every fit starts at the same values. Otherwise this does the same as
    /// <see cref="SampleWithRepairs(NutsOptions, RepairPolicy, CancellationToken)"/>.
    /// </remarks>
    /// <param name="options">The seed, number of chains and settings of the first fit. Use at least two chains.</param>
    /// <param name="startingValues">
    /// One set of values for all chains, or one set per chain. A set pairs the names of parameters with their values, in the form that
    /// the model declares.
    /// </param>
    /// <param name="policy">What may change, and how much work to allow. Null allows every change within the default limits.</param>
    /// <param name="cancellationToken">Cancels the series without a result.</param>
    /// <returns>The fit that passed, or the one that came closest, with a record of every fit.</returns>
    /// <exception cref="ArgumentNullException">The options are null, or the policy has no checks.</exception>
    /// <exception cref="ArgumentException">
    /// The settings, the policy or the starting values are invalid, there is only one chain, or a chain of the first fit finds no
    /// valid start.
    /// </exception>
    /// <exception cref="ArithmeticException">A named calculation gives a nonfinite result on a retained draw.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the series.</exception>
    /// <exception cref="InvalidOperationException">The graph cannot compile or the density leaves an element of a
    /// <see cref="FreeParameter"/> unused in direct gathers.</exception>
#pragma warning disable RS0026 // The required starting values separate the overloads. No call without them can select this one.
    [OverloadResolutionPriority(-1)] // As for Sample, a null by position means the argument that the other overload has there.
    public RepairedFit SampleWithRepairs(NutsOptions options, ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues,
        RepairPolicy? policy = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
        => Compile().SampleWithRepairs(options, startingValues, policy, cancellationToken);
}
