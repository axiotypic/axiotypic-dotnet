// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Equally weighted draws from the predictions of several models, in proportion to the model weights.</summary>
/// <remarks>
/// Every draw comes whole from one model, so it keeps the dependence between its values. The draws are in random order
/// in a single chain, so a summary has no R-hat and no effective sample size. Check those for each model.
/// </remarks>
public sealed class MixedPredictions : DrawSet
{
    internal MixedPredictions(VariableDraws[] variables, string[] models, ulong seed)
        : base(variables, order: RowOrder.SelectedAcrossChains) => (Models, Seed) = (Array.AsReadOnly(models), seed);

    /// <summary>Gets the name of the model that each draw comes from, in draw order.</summary>
    public IReadOnlyList<string> Models { get; }
    /// <summary>Gets the seed that selected the draws.</summary>
    public ulong Seed { get; }
}
