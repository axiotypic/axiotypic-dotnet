// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What the authors of an analysis tell the public about it, and what they release from its record. It never changes.</summary>
/// <remarks>
/// <para>
/// A <see cref="PublicReport"/> leaves out every text and value of the record that could describe the study, unless a method here
/// that starts with <c>Release</c> names it. Read the whole report before you save it.
/// </para>
/// Each control character in a text is an escape, such as \u000A for a line feed.
/// </remarks>
public sealed class Disclosure
{
    /// <summary>The number of digits that gives every double exactly.</summary>
    internal const int AllDigits = 17;

    private const int UsualDigits = 3;

    private Disclosure(AnalysisKind kind, string code, string dataAccess) => (Kind, Code, DataAccess) = (kind, code, dataAccess);

    private Disclosure(Disclosure other)
    {
        (Kind, Code, DataAccess) = (other.Kind, other.Code, other.DataAccess);
        (Registration, SignificantDigits, Remarks) = (other.Registration, other.SignificantDigits, other.Remarks);
        (ReleasesGrid, ReleasesEvidence, ReleasesPlanChangeReason) = (other.ReleasesGrid, other.ReleasesEvidence, other.ReleasesPlanChangeReason);
        (AllowsHashes, Reasons, Details, AttemptReasons) = (other.AllowsHashes, other.Reasons, other.Details, other.AttemptReasons);
    }

    /// <summary>Gets whether the analysis was planned.</summary>
    public AnalysisKind Kind { get; }

    /// <summary>Gets where the code of the analysis is, and which version of it ran.</summary>
    public string Code { get; }

    /// <summary>Gets how to get the rows, or why nobody can.</summary>
    public string DataAccess { get; }

    /// <summary>Gets where the plan was registered, or null if the authors name no place.</summary>
    public string? Registration { get; private init; }

    /// <summary>Gets what else the authors say, in the order given.</summary>
    public IReadOnlyList<string> Remarks { get; private init; } = ImmutableArray<string>.Empty;

    /// <summary>Gets the number of significant digits of each number that a method gave. The default is 3.</summary>
    public int SignificantDigits { get; private init; } = UsualDigits;

    internal bool ReleasesGrid { get; private init; }

    internal bool ReleasesEvidence { get; private init; }

    internal bool ReleasesPlanChangeReason { get; private init; }

    internal bool AllowsHashes { get; private init; }

    /// <summary>Gets the methods whose reason is released.</summary>
    internal ImmutableSortedSet<string> Reasons { get; private init; } = ImmutableSortedSet.Create<string>(StringComparer.Ordinal);

    /// <summary>Gets the reasons that are released, by the number of the attempt.</summary>
    internal ImmutableSortedDictionary<int, string> AttemptReasons { get; private init; } = ImmutableSortedDictionary<int, string>.Empty;

    /// <summary>Gets the names of the values that are released, by method.</summary>
    internal ImmutableSortedDictionary<string, ImmutableSortedSet<string>> Details { get; private init; } =
        ImmutableSortedDictionary.Create<string, ImmutableSortedSet<string>>(StringComparer.Ordinal);

    /// <summary>States what every report must say. It releases nothing that a report leaves out by default.</summary>
    /// <param name="kind">Whether the analysis was planned.</param>
    /// <param name="code">Where the code is, with its version, such as a link to one commit.</param>
    /// <param name="dataAccess">How to get the rows, such as where to apply and who decides. If nobody can, say why.</param>
    /// <exception cref="ArgumentException">A text is blank or is not valid text.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unknown.</exception>
    public static Disclosure Create(AnalysisKind kind, string code, string dataAccess) => Enum.IsDefined(kind)
        ? new Disclosure(kind, Text(code, nameof(code)), Text(dataAccess, nameof(dataAccess)))
        : throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of analysis is unknown.");

    /// <summary>Copies the disclosure with the place where the plan was registered.</summary>
    /// <param name="registration">The place, such as a DOI. Nothing checks it.</param>
    /// <exception cref="ArgumentException">The text is blank or is not valid text.</exception>
    public Disclosure WithRegistration(string registration) => new(this) { Registration = Text(registration, nameof(registration)) };

    /// <summary>Copies the disclosure with one more remark, such as a limit of the study that the record does not know.</summary>
    /// <param name="remark">The remark, in the authors' own words.</param>
    /// <exception cref="ArgumentException">The text is blank or is not valid text.</exception>
    public Disclosure WithRemark(string remark) => new(this) { Remarks = [.. Remarks, Text(remark, nameof(remark))] };

    /// <summary>Copies the disclosure with another number of digits for each number that a method gave.</summary>
    /// <remarks>
    /// Fewer digits do not make a small study safe. An estimate and its interval can fit only a few sets of counts even with
    /// three digits. The level of an interval keeps all of its digits.
    /// </remarks>
    /// <param name="digits">The number of significant digits, from 1 to 17. With 17, every number is exact. Use that for data
    /// that are public anyway.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is not from 1 to 17.</exception>
    public Disclosure WithSignificantDigits(int digits)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(digits, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(digits, AllDigits);
        return new(this) { SignificantDigits = digits };
    }

    /// <summary>Copies the disclosure and releases the rows that the study planned to have, if the plan has a grid.</summary>
    /// <remarks>A grid gives the number of trials in each cell. That makes it easier to work out the counts from the estimates.</remarks>
    public Disclosure ReleaseExpectedGrid() => new(this) { ReleasesGrid = true };

    /// <summary>Copies the disclosure and releases why a replication is independent of the earlier study.</summary>
    public Disclosure ReleaseEvidence() => new(this) { ReleasesEvidence = true };

    /// <summary>Copies the disclosure and releases why a replication has another plan than the earlier run.</summary>
    public Disclosure ReleasePlanChangeReason() => new(this) { ReleasesPlanChangeReason = true };

    /// <summary>Copies the disclosure and releases why a method failed or was blocked.</summary>
    /// <remarks>A reason can quote the study. If it does, leave it out and use <see cref="WithRemark"/>.</remarks>
    /// <param name="methodId">The name of the method in the plan. It has no effect if the method succeeded.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text.</exception>
    public Disclosure ReleaseReason(string methodId) => new(this) { Reasons = Reasons.Add(PlanText.Require(methodId, nameof(methodId))) };

    /// <summary>Copies the disclosure and releases why there was another attempt at the study.</summary>
    /// <remarks>
    /// A reason can quote the study. If it does, leave it out and use <see cref="WithRemark"/>. This releases the text that the attempt
    /// has now. A report refuses another text at the same place in the history, such as when two attempts changed places.
    /// </remarks>
    /// <param name="attempt">The attempt, from the history that you report.</param>
    /// <exception cref="ArgumentException">The attempt is the first run, which has no reason.</exception>
    public Disclosure ReleaseAttemptReason(StudyAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        return attempt.Record.Request.Reanalyzed is { } link ? ReleaseAttemptReason(attempt.Number, link.Reason)
            : throw new ArgumentException("The first run of a study has no reason.", nameof(attempt));
    }

    /// <summary>Copies the disclosure and releases one text as the reason for the attempt with this number.</summary>
    internal Disclosure ReleaseAttemptReason(int number, string reason) => new(this) { AttemptReasons = AttemptReasons.SetItem(number, reason) };

    /// <summary>Copies the disclosure and releases some of the other values that a method gave, such as a standard error.</summary>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="names">The names of the values, in <see cref="MethodOutcome.Details"/> or in
    /// <see cref="ReportedEffect.Details"/>. They have no effect if the method gave no estimates and has no such value.</param>
    /// <exception cref="ArgumentException">A name is blank or is not valid text.</exception>
    public Disclosure ReleaseDetails(string methodId, params string[] names)
    {
        PlanText.Require(methodId, nameof(methodId));
        ArgumentNullException.ThrowIfNull(names);
        foreach (var name in names)
        {
            PlanText.Require(name, nameof(names));
        }

        return new(this) { Details = Details.SetItem(methodId, Released(methodId).Union(names)) };
    }

    /// <summary>Copies the disclosure and lets a text from the record have a hash. Use it only if anyone can get the rows.</summary>
    /// <remarks>
    /// A name of a version, a reason or a value from a method can have a hash of the data, such as the 64 digits of SHA-256. With
    /// few rows, someone could try each possible count until the hash matches. A report refuses such a text without this choice.
    /// It never has the fingerprints of the record.
    /// </remarks>
    public Disclosure AllowHashes() => new(this) { AllowsHashes = true };

    /// <summary>Gets the names of the values that are released for a method.</summary>
    internal ImmutableSortedSet<string> Released(string methodId) =>
        Details.GetValueOrDefault(methodId) ?? ImmutableSortedSet.Create<string>(StringComparer.Ordinal);

    /// <summary>Rounds to the nearest number with this many significant digits, and a tie away from zero.</summary>
    /// <returns>The number, which is infinite if the largest double is too small for it.</returns>
    internal static double Round(double value, int digits) =>
        double.Parse(value.ToString($"E{digits - 1}", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture) + 0.0;

    private static string Text(string text, string parameter) => PlanText.ForRecord(PlanText.Require(text, parameter));
}
