// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Forms;
using StudyDesigner.Core.Pages;
using StudyDesigner.Core.Simulation;

namespace StudyDesigner.Core.Kinds;

/// <summary>
/// A kind of study. It is a module: it owns its inputs, its form, its results, its part of the report and the program that
/// <em>Show code</em> shows. Everything else works with any kind. Derive from <see cref="StudyKind{TInputs}"/> and add the new
/// kind to <see cref="StudyKinds.All"/>.
/// </summary>
public abstract class StudyKind
{
    private protected StudyKind(string name) => Name = name;

    /// <summary>The name that a person chooses.</summary>
    public string Name { get; }

    /// <summary>The inputs of a new study, or null if a person cannot start here because another page has to hand over the inputs.</summary>
    public abstract StudyInputs? CreateInputs();

    /// <summary>The form.</summary>
    /// <param name="inputs">Inputs of this kind, complete or not.</param>
    public abstract ImmutableArray<FormSection> GetForm(StudyInputs inputs);

    /// <summary>
    /// A new simulation that has not started, or null if the page comes from a calculation. A calculation follows each change of the
    /// inputs, and a simulation waits until a person starts it.
    /// </summary>
    /// <param name="inputs">Inputs of this kind without problems.</param>
    public abstract PageSimulation? CreateSimulation(StudyInputs inputs);

    /// <summary>
    /// Creates a function that calculates the page. It can keep results from one call to the next, so it serves one caller at a time.
    /// </summary>
    public abstract Func<StudyInputs, CancellationToken, StudyPage> CreatePlanner();

    /// <summary>The first table of the report.</summary>
    /// <param name="inputs">Inputs of this kind without problems.</param>
    public abstract ImmutableArray<Assumption> GetAssumptions(StudyInputs inputs);

    /// <summary>Writes a C# file-based app that calculates the numbers of the page with the Axiotypic libraries.</summary>
    /// <param name="inputs">Inputs of this kind without problems.</param>
    public abstract string CreateCode(StudyInputs inputs);
}
