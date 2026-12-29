// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Collects what each method did with one study, and then makes a <see cref="RunRecord"/>. Use it once.</summary>
/// <remarks>
/// <para>
/// Start with <see cref="BoundAnalysis.StartRun"/>. Call <see cref="Record"/> at most once
/// per method, then <see cref="Finish()"/> once for the whole study. Recording an outcome
/// does not run the method or verify that its estimates came from the study.
/// </para>
/// This type is not safe for use by several threads at once. Methods can run in parallel, and one thread then
/// records their outcomes.
/// </remarks>
public sealed class AnalysisRun
{
    private readonly BoundAnalysis _bound;
    private readonly Dictionary<string, MethodOutcome> _outcomes = new(StringComparer.Ordinal);
    private bool _isFinished;

    internal AnalysisRun(BoundAnalysis bound) => _bound = bound;

    /// <summary>Adds the outcome of one method.</summary>
    /// <param name="outcome">An outcome for the study that started this run.</param>
    /// <exception cref="ArgumentException">The outcome is for another binding of a study, or the run has one for this method
    /// already.</exception>
    /// <exception cref="InvalidOperationException">The run is finished.</exception>
    public void Record(MethodOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        CheckOpen();
        if (outcome.Source != _bound)
        {
            throw new ArgumentException("The outcome is not for the study that started this run.", nameof(outcome));
        }

        if (!_outcomes.TryAdd(outcome.MethodId, outcome))
        {
            throw new ArgumentException($"The run has an outcome for {PlanText.Show(outcome.MethodId)} already.", nameof(outcome));
        }
    }

    /// <summary>Makes the record and closes the run.</summary>
    /// <remarks>A method with no outcome gets the status <see cref="MethodStatus.NotAttempted"/>.</remarks>
    /// <exception cref="InvalidOperationException">The run is finished.</exception>
    public RunRecord Finish() => Finish(RunEnvironment.Current);

    // The bytes of a file depend on the system, so a test of them has to choose one.
    internal RunRecord Finish(RunEnvironment environment)
    {
        CheckOpen();
        var seed = _bound.Request.Seed;
        var outcomes = _bound.Plan.Methods.Select(method => _outcomes.TryGetValue(method.Id, out var outcome)
            ? outcome.ForRecord(method, seed) : MethodOutcome.ForRecord(method, seed, MethodStatus.NotAttempted)).ToArray();
        var record = new RunRecord(_bound.Plan, _bound.Data.StudyId, _bound.Data.Revision, _bound.Request, _bound.Fingerprint,
            environment, [.. _bound.Notes], outcomes);
        _isFinished = true;
        return record;
    }

    private void CheckOpen()
    {
        if (_isFinished)
        {
            throw new InvalidOperationException("The run is finished. Start another one with StartRun.");
        }
    }
}
