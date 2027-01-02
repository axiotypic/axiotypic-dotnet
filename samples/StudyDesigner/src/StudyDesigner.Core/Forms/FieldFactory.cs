// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Forms;

/// <summary>Starts a form for the inputs of a study.</summary>
public static class FieldFactory
{
    /// <summary>Creates a factory for the fields of the inputs.</summary>
    /// <typeparam name="TInputs">The type of the inputs.</typeparam>
    /// <param name="inputs">The inputs, complete or not.</param>
    public static FieldFactory<TInputs> For<TInputs>(TInputs inputs)
        where TInputs : StudyInputs
    {
        ArgumentNullException.ThrowIfNull(inputs);

        // A field shows one problem at a time. Everybody starts with some inputs empty. The results ask for those, and a mark would look
        // like a mistake.
        var problems = inputs.GetProblems().DistinctBy(problem => problem.Field).Where(problem => problem.Start is null)
            .ToDictionary(problem => problem.Field, problem => problem.Message);

        // A change can arrive after a person chose another kind of study. It then belongs to nothing on the page.
        return new(problems, static (latest, change) => latest is TInputs typed ? change(typed) : latest);
    }
}
