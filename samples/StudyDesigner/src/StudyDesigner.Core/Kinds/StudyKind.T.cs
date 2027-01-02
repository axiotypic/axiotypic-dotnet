// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Forms;
using StudyDesigner.Core.Pages;
using StudyDesigner.Core.Simulation;

namespace StudyDesigner.Core.Kinds;

/// <summary>A kind of study with inputs of a known type. The methods that a module writes get inputs that are already checked.</summary>
/// <typeparam name="TInputs">The type of the inputs.</typeparam>
/// <param name="name">The name that a person chooses.</param>
public abstract class StudyKind<TInputs>(string name) : StudyKind(name)
    where TInputs : StudyInputs
{
    /// <inheritdoc/>
    public sealed override ImmutableArray<FormSection> GetForm(StudyInputs inputs) => GetForm(Read(inputs));

    /// <inheritdoc/>
    public sealed override PageSimulation? CreateSimulation(StudyInputs inputs) => CreateSimulation(ReadComplete(inputs));

    /// <inheritdoc/>
    public sealed override Func<StudyInputs, CancellationToken, StudyPage> CreatePlanner()
    {
        var calculate = CreateCalculation();
        return (inputs, cancellationToken) => calculate(ReadComplete(inputs), cancellationToken);
    }

    /// <inheritdoc/>
    public sealed override ImmutableArray<Assumption> GetAssumptions(StudyInputs inputs) => [.. GetAssumptions(ReadComplete(inputs))];

    /// <inheritdoc/>
    public sealed override string CreateCode(StudyInputs inputs) => CreateCode(ReadComplete(inputs));

    /// <summary>The form.</summary>
    /// <param name="inputs">The inputs, complete or not.</param>
    protected abstract ImmutableArray<FormSection> GetForm(TInputs inputs);

    /// <summary>A new simulation, or null if these inputs need none.</summary>
    /// <param name="inputs">Inputs without problems.</param>
    protected virtual PageSimulation? CreateSimulation(TInputs inputs) => null;

    /// <summary>Creates the function that calculates the page for inputs without problems that need no simulation.</summary>
    protected abstract Func<TInputs, CancellationToken, StudyPage> CreateCalculation();

    /// <summary>The first table of the report.</summary>
    /// <param name="inputs">Inputs without problems.</param>
    protected abstract IEnumerable<Assumption> GetAssumptions(TInputs inputs);

    /// <summary>Writes the program that <em>Show code</em> shows.</summary>
    /// <param name="inputs">Inputs without problems.</param>
    protected abstract string CreateCode(TInputs inputs);

    private TInputs Read(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return inputs is TInputs typed && inputs.Kind == this
            ? typed
            : throw new ArgumentException("The inputs belong to another kind of study.", nameof(inputs));
    }

    private TInputs ReadComplete(StudyInputs inputs)
    {
        var typed = Read(inputs);
        return typed.GetProblems() is []
            ? typed
            : throw new ArgumentException("The inputs are not complete.", nameof(inputs));
    }
}
