// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Kinds;

namespace StudyDesigner.Core;

/// <summary>
/// Everything a person enters for one study. Each kind of study has a record of its own. A number is <see cref="double.NaN"/>
/// while its box is empty, so the inputs can hold anything a person can type. Only <see cref="GetProblems"/> says whether there
/// can be results.
/// </summary>
public abstract record StudyInputs
{
    /// <summary>The kind of study that these inputs belong to.</summary>
    public abstract StudyKind Kind { get; }

    /// <summary>
    /// What a person has to change before there can be results. It is empty if the inputs are complete. If an input has several
    /// problems, a person sees only the first one.
    /// </summary>
    public abstract ImmutableArray<InputProblem> GetProblems();

    /// <summary>Adds the parts that other kinds of study can use too.</summary>
    /// <param name="parts">The parts so far.</param>
    /// <returns>The parts with those of these inputs. A part of the same type is replaced.</returns>
    public virtual SharedParts Share(SharedParts parts) => parts;

    /// <summary>Takes over what a person entered for another kind of study.</summary>
    /// <param name="parts">The parts to choose from. They can lack some or all of those that this kind uses.</param>
    public virtual StudyInputs Take(SharedParts parts) => this;
}
