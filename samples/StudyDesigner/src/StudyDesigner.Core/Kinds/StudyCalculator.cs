// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Pages;

namespace StudyDesigner.Core.Kinds;

/// <summary>
/// Calculates the page of a study of any kind. It keeps the results that do not change while a person drags the size. One
/// calculator serves one caller at a time.
/// </summary>
public sealed class StudyCalculator
{
    private (StudyKind Kind, Func<StudyInputs, CancellationToken, StudyPage> Calculate)? _current;

    /// <summary>Calculates the page.</summary>
    /// <param name="inputs">Inputs without problems that need no simulation.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public StudyPage Calculate(StudyInputs inputs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (_current is not { } current || current.Kind != inputs.Kind)
        {
            _current = current = (inputs.Kind, inputs.Kind.CreatePlanner());
        }

        return current.Calculate(inputs, cancellationToken);
    }
}
