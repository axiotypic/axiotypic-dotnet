// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core;

/// <summary>Collects what is wrong with the inputs of a study.</summary>
internal sealed class ProblemList
{
    private readonly ImmutableArray<InputProblem>.Builder _problems = ImmutableArray.CreateBuilder<InputProblem>();

    public void Add(InputProblem problem) => _problems.Add(problem);

    /// <summary>Adds a problem if an input is not what it has to be.</summary>
    public void Require(string field, bool isMet, string message)
    {
        if (!isMet)
        {
            Add(new(field, message));
        }
    }

    public ImmutableArray<InputProblem> ToImmutable() => _problems.ToImmutable();
}
