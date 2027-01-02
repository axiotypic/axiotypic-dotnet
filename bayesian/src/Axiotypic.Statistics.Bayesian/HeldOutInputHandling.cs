// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What to do with the priors and inputs of a model when a refit leaves out rows.</summary>
/// <remarks>
/// A held-out score is fair only if nothing in the training fit came from the held-out responses. The model holds numbers
/// and cannot see how you calculated them. So the choice to reuse them is yours.
/// </remarks>
public enum HeldOutInputHandling
{
    /// <summary>
    /// Refuses a model that has an input with one value per row, a <see cref="Functions.Custom"/> function, a
    /// <see cref="CustomDistribution"/>, a <see cref="CustomCountDistribution"/> or log likelihoods from
    /// <see cref="Model.ObserveLogLikelihoods"/>. This is what happens if you make no choice.
    /// </summary>
    Refuse,

    /// <summary>
    /// Keeps the priors and inputs that the model declares, and leaves out only the likelihood of the held-out rows.
    /// </summary>
    /// <remarks>
    /// Use it if no prior or input was calculated from the responses. A predictor that you measured on its own is safe,
    /// such as a dose or an age. These are not safe, because each can carry a held-out response into the training fit:
    /// <list type="bullet">
    /// <item><description>an average of the responses, for example of each group</description></item>
    /// <item><description>the previous response in a series</description></item>
    /// <item><description>a missing predictor that you filled in from the responses</description></item>
    /// <item><description>a prior that you set from the responses</description></item>
    /// </list>
    /// For such a model, calculate the input again from the training rows of each split and pass a rebuild function.
    /// </remarks>
    KeepAsFitted,
}
