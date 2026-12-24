// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Bayesian;

/// <summary>Joint draws that another program made, with only what its file says about them.</summary>
/// <remarks>
/// <para>
/// The draws give summaries and can be a source for <see cref="ParameterDraws.BeginUpdate"/>. The file does not say which
/// variables are parameters, so a model that you declare again cannot predict from them.
/// </para>
/// <para>
/// <see cref="ParameterDraws.Import"/> has the statistics of the original run. <see cref="ParameterDraws.Sampler"/> is
/// null, because the file lacks the settings and the energies that it holds.
/// </para>
/// </remarks>
public sealed class ImportedPosterior : ParameterDraws
{
    internal ImportedPosterior(SavedDraws saved) : base(saved)
    {
    }

    private ImportedPosterior(ImportedPosterior source, PosteriorVariable[] variables)
        : base(source.Seed, variables, source.Parameters, source.Importance, source)
    {
    }

    /// <summary>Reads draws that NetMC saved in its format 1, and leaves the stream open.</summary>
    /// <param name="source">The stream, which must end where the file ends. The import never writes to it.</param>
    /// <param name="randomStreams">
    /// The scheme for the random numbers of every later step. The only one is <see cref="PhiloxStreams.Scheme"/>.
    /// </param>
    /// <param name="limits">
    /// The limits that the file must meet, or null for the defaults with a <see cref="SavedFileLimits.MaxFileBytes"/> of
    /// 256 MiB. Only that limit and <see cref="SavedFileLimits.MaxDepth"/> apply. The file is text, and reading it can take
    /// more than ten times its length in memory.
    /// </param>
    /// <remarks>
    /// NetMC uses another generator, so its seed cannot reproduce here the draws that NetMC would make next. The import
    /// keeps the seed, which is that of the last step in NetMC. A later step uses it with the scheme that you choose, unless
    /// you give another seed. A draw with no weight can have an infinite value in the file. It becomes NaN.
    /// </remarks>
    /// <exception cref="ArgumentException">The scheme is unknown.</exception>
    /// <exception cref="FormatException">
    /// The file is damaged, unknown or larger than a limit.
    /// </exception>
    public static ImportedPosterior FromNetMC(Stream source, string randomStreams, SavedFileLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(randomStreams);
        return randomStreams == InferenceStreams.Scheme
            ? NetMCFormat.Read(source, limits ?? NetMCFormat.DefaultLimits)
            : throw new ArgumentException($"Unknown random stream scheme. Use '{InferenceStreams.Scheme}'.", nameof(randomStreams));
    }

    /// <summary>Gets a check of the accumulated weights, or null if every draw counts equally.</summary>
    /// <remarks>The library calculates it from the raw weights, because the file does not hold one.</remarks>
    public WeightCheck? WeightCheck => Importance?.Check;

    /// <summary>Borrows the unsmoothed log weights in [chain, draw] order, or an empty tensor if every draw counts equally.</summary>
    public ReadOnlyTensorSpan<double> RawLogWeights() =>
        Importance is null ? default : new(Importance.Raw, [Chains, Draws]);

    /// <summary>Keeps selected variables with unchanged weights and joint draw indices.</summary>
    public ImportedPosterior Keep(params string[] names) => new(this, Select(names));
}

/// <summary>What NetMC did to make one draw of the original fit.</summary>
/// <param name="LogDensity">The log density at the draw, up to a constant.</param>
/// <param name="MeanAcceptance">The mean acceptance probability along the trajectory.</param>
/// <param name="StepSize">The step size of the trajectory.</param>
/// <param name="Depth">The number of times the trajectory doubled.</param>
/// <param name="LeapfrogSteps">The number of leapfrog steps.</param>
/// <param name="Diverged">Whether the trajectory diverged.</param>
public readonly record struct ImportedDrawDiagnostics(double LogDensity, double MeanAcceptance, double StepSize, int Depth,
    int LeapfrogSteps, bool Diverged);

/// <summary>The history of imported draws, as far as their file tells it.</summary>
/// <remarks>
/// The settings, the energies, the reasons to stop and the warm-up are unknown. The statistics describe the original
/// draws, so do not match them with the rows after an update.
/// </remarks>
public sealed class ImportedRun
{
    private readonly ImportedDrawDiagnostics[][] _chains;

    internal ImportedRun(uint updateCount, int moveCount, ImportedDrawDiagnostics[][] chains) =>
        (UpdateCount, MoveCount, _chains) = (updateCount, moveCount, chains);

    /// <summary>Gets the number of updates before the import.</summary>
    public uint UpdateCount { get; }

    /// <summary>Whether the file leaves out how some of the updates went.</summary>
    /// <remarks>
    /// A file describes only the last update. If there were more, an earlier one can have failed its weight check and
    /// moved the draws. Nothing in the file shows that.
    /// </remarks>
    public bool HasUnknownUpdates => UpdateCount > 1;

    /// <summary>Gets how often the last update moved each draw, or 0 if it did not select and move them.</summary>
    /// <remarks>
    /// <para>
    /// NetMC does this when the weights are too uneven. Each chain selects from its own draws, so R-hat can compare the
    /// chains if there are several, and a high value warns that they disagree. Draws from
    /// <see cref="UpdateModel.ResampleAndMove"/> have no R-hat, because that selection runs across all chains. Neither has
    /// an effective sample size.
    /// </para>
    /// <para>
    /// The file has no other record of the moves. It does not say which draws descend from the same one, so the weight
    /// check of a later update counts each as separate and can look better than it should.
    /// </para>
    /// </remarks>
    public int MoveCount { get; }

    /// <summary>Gets the number of draws per chain in the original fit.</summary>
    public int Draws => _chains[0].Length;

    /// <summary>Gets the statistics of the original draws in one chain.</summary>
    public ReadOnlySpan<ImportedDrawDiagnostics> Statistics(int chain) => _chains[chain];

    /// <summary>Gets the number of divergent draws in the original fit, excluding warm-up.</summary>
    public int Divergences => _chains.Sum(chain => chain.Count(draw => draw.Diverged));

    internal int Chains => _chains.Length;

    // Without moves, copies of an original draw are neighbors. After them, nothing says which rows are copies.
    internal int SourceDraws(int draws) => MoveCount > 0 ? draws : Draws;
}

public abstract partial class ParameterDraws
{
    /// <summary>Gets the history of the draws before their import, or null if this library made them.</summary>
    /// <remarks>Updates and selections keep it, and so does a saved file.</remarks>
    public ImportedRun? Import { get; private protected init; }

    // An unweighted import can already have several rows for each draw of the original fit.
    internal int OriginalDraws => Importance?.OriginalDraws ?? Import?.SourceDraws(Draws) ?? Draws;
}

public sealed partial class PosteriorVariable
{
    /// <summary>Whether the variable came from another program, which does not say if it is a parameter or a calculation.</summary>
    /// <remarks><see cref="IsDeterministic"/> is then false. The file also has no dimension or design for it.</remarks>
    public bool IsImported { get; internal init; }

    /// <summary>Gets the basis functions of the curve that an imported variable describes, or null for any other variable.</summary>
    /// <remarks>
    /// The elements are in the order of the functions and have standard normal priors. The curve at x is the sum over the
    /// functions of element × weight × function at x. The weights come from
    /// <see cref="HilbertSpaceBasis.Weights(double, double, Span{double})"/> with the length scale and the variance, which is
    /// the square of NetMC's amplitude. They can differ for each draw. If one of them was a constant, the file does not hold
    /// it. An update keeps the basis for a variable that you retain.
    /// </remarks>
    public HilbertSpaceBasis? CurveBasis { get; internal init; }
}
