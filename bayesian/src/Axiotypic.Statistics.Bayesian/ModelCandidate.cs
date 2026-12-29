// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A named model with a prior mass and keyed outputs for Bayesian model averaging.</summary>
public sealed class ModelCandidate
{
    /// <summary>Declares the model and the variables to predict together.</summary>
    /// <param name="name">Stable model identifier, compared ordinally.</param>
    /// <param name="priorMass">Finite nonnegative relative mass before observing any batch.</param>
    /// <param name="model">A model with proper priors and identified observations.</param>
    /// <param name="seed">Seed for prior draws, posterior resampling and optional simulation. Use distinct seeds across models.</param>
    /// <param name="transformation">Response transformation used for the evidence, including its parameters, or "identity".</param>
    /// <param name="targets">One declaration per predicted variable with its ordered row keys, units and conditioning rule.</param>
    public ModelCandidate(string name, double priorMass, CompiledModel model, ulong seed, string transformation,
        IEnumerable<ObservationTarget> targets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!double.IsFinite(priorMass) || priorMass < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(priorMass));
        }

        ArgumentNullException.ThrowIfNull(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(transformation);
        ArgumentNullException.ThrowIfNull(targets);
        var outputs = targets.ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (outputs.Length == 0 || outputs.Any(t => t is null || !names.Add(t.Name)))
        {
            throw new ArgumentException("Supply at least one target and each output name once.", nameof(targets));
        }

        Name = name;
        PriorMass = priorMass;
        Model = model;
        Seed = seed;
        Transformation = transformation;
        Array.Sort(outputs, (a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
        Targets = Array.AsReadOnly(outputs);
    }

    /// <summary>Gets the stable model identifier.</summary>
    public string Name { get; }
    /// <summary>Gets the prior mass before normalization.</summary>
    public double PriorMass { get; }
    /// <summary>Gets the model for both evidence and prediction.</summary>
    public CompiledModel Model { get; }
    /// <summary>Gets the seed for this model.</summary>
    public ulong Seed { get; }
    /// <summary>Gets the transformation of the observed data.</summary>
    public string Transformation { get; }
    /// <summary>Gets the declared prediction targets in ordinal name order.</summary>
    public IReadOnlyList<ObservationTarget> Targets { get; }

    internal void CheckTargets(ModelCandidate other)
    {
        if (Targets.Count != other.Targets.Count)
        {
            throw new ArgumentException("The numbers of prediction targets differ.", nameof(other));
        }

        for (var i = 0; i < Targets.Count; i++)
        {
            var target = Targets[i];
            var candidate = other.Targets[i];
            var reason = target.Name != candidate.Name ? "The output names differ." : target.Mismatch(candidate);
            if (reason is not null)
            {
                throw new ArgumentException($"Cannot mix '{target.Name}' from '{Name}' and '{other.Name}'. {reason}", nameof(other));
            }
        }
    }
}
