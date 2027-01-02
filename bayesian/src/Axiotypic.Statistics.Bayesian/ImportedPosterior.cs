// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Bayesian;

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

    private ImportedPosterior(ImportedPosterior source, VariableDraws[] variables)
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
    /// <remarks>
    /// The view does not copy. To keep a copy, call <c>FlattenTo</c> or <c>CopyTo</c> on it.
    /// <see cref="DrawSet.ToWeightArray"/> copies the normalized weights, which estimates use.
    /// </remarks>
    public ReadOnlyTensorSpan<double> RawLogWeights() =>
        Importance is null ? default : new(Importance.Raw, [Chains, Draws]);

    /// <summary>Keeps selected variables with unchanged weights and joint draw indices.</summary>
    public ImportedPosterior Keep(params string[] names) => new(this, Select(names));
}
