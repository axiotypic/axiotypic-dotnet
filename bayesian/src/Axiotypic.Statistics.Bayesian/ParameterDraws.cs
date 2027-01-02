// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Joint draws of named quantities from a prior, fit, import or update.</summary>
/// <remarks>
/// Use a compatible model to predict from its prior or posterior draws. An
/// <see cref="ImportedPosterior"/> can be summarized and updated, but lacks the
/// parameter declarations needed to predict with a reconstructed model. After
/// an update, use summaries that account for the new weights.
/// </remarks>
public closed partial class ParameterDraws : DrawSet
{
    private RankDiagnostics[]? _quantityRanks;

    // F# ignores closed, so only the constructors keep other assemblies from deriving there.
    private protected ParameterDraws(ulong seed, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters,
        ImportanceWeights? importance = null, ParameterDraws? source = null, RowOrder? selection = null, int moves = 0)
        : base(variables, importance, selection ?? source?.Order ?? RowOrder.Steps)
    {
        Seed = seed;
        Parameters = parameters;
        MoveCount = checked((source?.MoveCount ?? 0) + moves);
        Lineage = source?.Lineage;
        AppliedUpdates = source?.AppliedUpdates ?? ImmutableStack<object>.Empty;
        Sampler = source?.Sampler;
        Import = source?.Import;
        IsReloaded = source?.IsReloaded == true;
        KnownParameterCount = source?.KnownParameterCount ?? 0;
        Responses = source?.Responses ?? [];
        // A new conditional parameter makes a new joint proposal. An ordinary reweight
        // or a variable selection keeps the identity of each existing row.
        RowIds = source?.Parameters.Count == parameters.Count ? source.RowIds : null;
    }

    // Share only the identities of applied batches, so predictions can check earlier updates
    // without keeping their draw buffers alive. A saved file cannot identify a live batch.
    internal ImmutableStack<object> AppliedUpdates { get; private protected init; } = ImmutableStack<object>.Empty;

    // Whether these draws, or those that they were made from, came from a file.
    internal bool IsReloaded { get; private protected init; }

    // How many parameters the original model has at least. An update can add parameters. A file with updated draws says
    // how many came first only if it has the results of warm-up. The number is 0 if it does not, and for new prior draws.
    internal int KnownParameterCount { get; private protected init; }

    // The likelihood of the original fit. Prior draws and imported draws have none, and an update does not add its own.
    internal ResponseRecord[] Responses { get; private protected init; } = [];

    internal ParticleLineage? Lineage { get; private protected init; }
    internal int[]? RowIds { get; private protected init; }
    internal int RowId(int index) => RowIds?[index] ?? index;

    // Expansion repeats each original particle consecutively within its chain.
    internal int SourceId(int index)
    {
        var particle = index / (Draws / OriginalDraws);
        return Lineage?.Groups[particle] ?? particle;
    }

    // The rank diagnostics of each item in Quantities, in the same order. The draws never change and the limits of a check
    // do not affect these values, so every check of this set can share them. They are kept only once all of them are known,
    // so a canceled check leaves nothing behind. Checks that start before that each do the work. A lock would save it, but a
    // caller that waits for a lock cannot be canceled. The set does not keep the workspace.
    internal IReadOnlyList<RankDiagnostics> QuantityRanks(RankWorkspace workspace, SummaryCancellation cancellation)
    {
        if (Volatile.Read(ref _quantityRanks) is { } known)
        {
            return known;
        }

        RankDiagnostics[] ranks = [.. Quantities.Select(quantity => SamplingCheck.EvaluateRanks(quantity, workspace, cancellation))];
        return Interlocked.CompareExchange(ref _quantityRanks, ranks, null) ?? ranks;
    }

    /// <summary>Gets the settings and transitions of the original NUTS run, or null if there is no record of one.</summary>
    /// <remarks>
    /// Draws that began with the prior had no such run. For imported draws, <see cref="Import"/> has what the file says about it.
    /// </remarks>
    public SamplerDiagnostics? Sampler { get; private protected init; }

    /// <summary>Checks retained transitions and the rank diagnostics of every quantity. Null selects the default limits.</summary>
    /// <remarks>
    /// Of warm-up it checks only the number of steps. With fewer than 20 the sampler cannot learn a scale for each parameter, so
    /// the check does not pass unless <see cref="NutsOptions.AdaptMass"/> is false.
    /// Missing records appear in <see cref="SamplingCheck.Unavailable"/>. For weighted or importance-selected draws,
    /// every other check is unavailable. Check the original fit before updating or resampling it, and before
    /// <see cref="Posterior.Keep"/> drops a parameter. Without the draws of every parameter, the rank diagnostics are
    /// incomplete, and the check cannot pass.
    /// <para>
    /// The first check computes the rank diagnostics and keeps three numbers for each quantity. Later checks of the same
    /// object reuse them, even with other limits. A canceled check keeps none.
    /// </para>
    /// </remarks>
#pragma warning disable RS0027 // Requiring both arguments on the token overload preserves existing calls.
    public SamplingCheck CheckSampling(SamplingCheckOptions? options = null) => CheckSampling(options, CancellationToken.None);
#pragma warning restore RS0027

    /// <summary>Checks retained transitions and the rank diagnostics of every quantity, and can stop early.</summary>
    /// <param name="options">The limits, or null for the default limits.</param>
    /// <param name="cancellationToken">Stops the check before the next chain, quantity or step of the ranking.</param>
    /// <returns>The same findings as <see cref="CheckSampling(SamplingCheckOptions?)"/>, whose remarks apply here too.</returns>
    /// <remarks>
    /// The check runs on the calling thread. It reads the token before any work, before it copies the draws of each
    /// quantity, between the steps of the ranking and before it returns. A step that has started, such as the copy or the
    /// sort of one quantity, finishes first. A canceled check returns no findings and leaves the draws as they were, so you
    /// can check them again.
    /// </remarks>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public SamplingCheck CheckSampling(SamplingCheckOptions? options, CancellationToken cancellationToken) =>
        CheckSamplingCore(options, new SummaryCancellation(cancellationToken));

    internal SamplingCheck CheckSamplingCore(SamplingCheckOptions? options, SummaryCancellation cancellation) =>
        new(this, options ?? new SamplingCheckOptions(), cancellation: cancellation);

    /// <summary>Pairs one scalar quantity with its retained transitions. Null selects the default limits for the check.</summary>
    /// <remarks>
    /// Choose a quantity from this fit or from its named calculations and expected responses. This call
    /// refuses a quantity that does not match, but it does not check sampling. The first read of
    /// <see cref="SamplingTrace.Check"/> does that, for every quantity in the fit and the selected prediction. It does
    /// not read <see cref="SamplerDiagnostics.Warmup"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The quantity is null.</exception>
    /// <exception cref="ArgumentException">The quantity comes from another fit, has different indices or is a simulation.</exception>
    /// <exception cref="InvalidOperationException">The draws lack matching transitions or have been updated or selected.</exception>
    public SamplingTrace Trace(ElementDraws quantity, SamplingCheckOptions? options = null) =>
        new(this, quantity, options ?? new SamplingCheckOptions());

    /// <summary>Gets the cumulative number of MCMC sweeps per particle across updates.</summary>
    /// <remarks>It includes <see cref="ImportedRun.MoveCount"/>, and no moves that an import does not know about.</remarks>
    public int MoveCount { get; }

    /// <summary>Gets the user seed for the original draws.</summary>
    public ulong Seed { get; }
    internal IReadOnlyList<ModelParameter> Parameters { get; }
}
