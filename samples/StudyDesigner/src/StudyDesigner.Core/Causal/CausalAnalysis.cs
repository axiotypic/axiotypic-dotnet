// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Causal;

/// <summary>What a graph says about a question.</summary>
public sealed record CausalAnalysis
{
    /// <summary>The inputs that these results belong to. They have no problems.</summary>
    public required CausalInputs Inputs { get; init; }

    /// <summary>
    /// A variable whose causes explain more than all of it, with the share that they explain. No data can have such effects, so
    /// the results then have no numbers.
    /// </summary>
    public (int Variable, double Explained)? Impossible { get; init; }

    /// <summary>The whole effect of the cause on the outcome, in standard deviations.</summary>
    public double Effect { get; init; } = double.NaN;

    /// <summary>The arrows that carry the effect.</summary>
    public required ImmutableHashSet<(int From, int To)> EffectArrows { get; init; }

    /// <summary>The choice that the inputs make.</summary>
    public required Choice Current { get; init; }

    /// <summary>
    /// The choices, valid ones first and then the ones that need the fewest people. With many variables it holds only the most
    /// useful ones.
    /// </summary>
    public required ImmutableArray<Choice> Choices { get; init; }

    /// <summary>The number of choices that there are.</summary>
    public required int ChoiceCount { get; init; }

    /// <summary>Whether some choice of measured variables answers the question.</summary>
    public required bool HasAnswer { get; init; }

    /// <summary>Why no choice answers the question, or null if one does.</summary>
    public ChoiceFault? Obstacle { get; init; }

    /// <summary>The valid choice that needs the fewest people, or null if there is none.</summary>
    public Choice? Best => Choices is [{ IsValid: true } best, ..] ? best : null;

    /// <summary>An analysis that answers the question although no choice does, or null if there is none or a choice does.</summary>
    public FrontDoor? FrontDoor { get; init; }

    /// <summary>The changes after which a choice answers the question. It is empty if one does already.</summary>
    public ImmutableArray<Remedy> Remedies { get; init; } = [];

    /// <summary>What the data should show if the graph is right.</summary>
    public required ImmutableArray<Prediction> Predictions { get; init; }

    /// <summary>Whether <see cref="Predictions"/> has all of them.</summary>
    public required bool HasAllPredictions { get; init; }

    /// <summary>Whether <see cref="Choices"/> has all of them.</summary>
    public bool HasAllChoices => Choices.Length == ChoiceCount;

    /// <summary>What the page explains about the current choice: what stops every choice, or else its own first fault.</summary>
    public ChoiceFault? MainFault => Obstacle ?? (Current.IsValid ? null : Current.Faults[0]);

    /// <summary>What an arrow does for the question.</summary>
    /// <param name="from">The cause.</param>
    /// <param name="to">What it affects.</param>
    public ArrowKind GetKind(int from, int to) => MainFault?.Arrows.Contains((from, to)) == true ? ArrowKind.Bias
        : EffectArrows.Contains((from, to)) ? ArrowKind.Effect
        : ArrowKind.Other;
}
