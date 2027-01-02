// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Pages;

namespace StudyDesigner.Core.Simulation;

/// <summary>
/// What a page knows about a simulation, before, during and after it. A kind of study that needs simulated studies derives its own.
/// </summary>
public abstract record PageSimulation
{
    /// <summary>Whether these results also hold for other inputs. Not every input changes a simulation.</summary>
    /// <param name="inputs">The other inputs, of any kind.</param>
    public abstract bool IsFor(StudyInputs inputs);

    /// <summary>Puts what is known so far into words and charts.</summary>
    /// <param name="inputs">Inputs that the results hold for.</param>
    public abstract StudyPage CreatePage(StudyInputs inputs);

    /// <summary>Runs the simulation from the start, on other threads.</summary>
    /// <param name="report">Receives the state about ten times a second.</param>
    /// <param name="workers">How many studies to analyze at once.</param>
    /// <param name="cancellationToken">Stops the simulation. It then returns what has finished.</param>
    /// <returns>The state at the end.</returns>
    public abstract Task<PageSimulation> RunAsync(
        Action<PageSimulation> report, int workers, CancellationToken cancellationToken = default);
}
