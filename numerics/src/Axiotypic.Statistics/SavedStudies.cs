// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Simulated studies from a file that <see cref="StudySimulation.Save"/> wrote.</summary>
public sealed class SavedStudies
{
    internal SavedStudies(IReadOnlyList<StudySimulationReport<SavedStudyResult>> reports, IReadOnlyList<string> valueNames,
        IReadOnlyDictionary<string, string> settings) =>
        (Reports, ValueNames, Settings) = (reports, valueNames, settings);

    /// <summary>Gets the reports in the order in which they were saved.</summary>
    /// <remarks>
    /// They have the same studies, counts, true effects and random streams as before. Read a number of a result by its name, as in
    /// <c>report.GetRate(result => result["p"] &lt;= 0.05)</c>. A <see cref="SavedStudyException"/> stands for each exception.
    /// </remarks>
    public IReadOnlyList<StudySimulationReport<SavedStudyResult>> Reports { get; }

    /// <summary>Gets the names of the numbers that each result has.</summary>
    public IReadOnlyList<string> ValueNames { get; }

    /// <summary>Gets what the author of the file wrote down about the simulation, by name.</summary>
    /// <remarks>Nothing checks that these texts describe what the program did.</remarks>
    public IReadOnlyDictionary<string, string> Settings { get; }
}
