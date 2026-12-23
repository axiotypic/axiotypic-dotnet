// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>How a release orders against what a database has applied.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReleaseOrder>))]
public enum ReleaseOrder
{
    /// <summary>The two cannot be ordered, or they are one release with two different files. Refused.</summary>
    [JsonStringEnumMemberName("unordered")]
    Unordered,

    /// <summary>The release is older. Refused.</summary>
    [JsonStringEnumMemberName("older")]
    Older,

    /// <summary>Another repository has published since this one did. Refused.</summary>
    [JsonStringEnumMemberName("movedAway")]
    MovedAway,

    /// <summary>The database has applied nothing.</summary>
    [JsonStringEnumMemberName("first")]
    First,

    /// <summary>No row since the repository last took the database over names a release.</summary>
    [JsonStringEnumMemberName("noPriorRelease")]
    NoPriorRelease,

    /// <summary>Only other repositories have published.</summary>
    [JsonStringEnumMemberName("movedHere")]
    MovedHere,

    /// <summary>Another repository has published since this one did, and the request says the database returns from it.</summary>
    [JsonStringEnumMemberName("movedBack")]
    MovedBack,

    /// <summary>The release is newer.</summary>
    [JsonStringEnumMemberName("newer")]
    Newer,

    /// <summary>The same release from the same file.</summary>
    [JsonStringEnumMemberName("retry")]
    Retry,
}

/// <summary>The journal row a release was ordered against.</summary>
public sealed record PriorRelease
{
    /// <summary>How the release orders against it.</summary>
    public required ReleaseOrder Order { get; init; }

    /// <summary>The row's repository.</summary>
    public string? Repository { get; init; }

    /// <summary>The row's release.</summary>
    public string? Release { get; init; }

    /// <summary>When it was applied.</summary>
    public DateTimeOffset? AppliedAt { get; init; }

    /// <summary>The comparison in words.</summary>
    public required string Message { get; init; }
}

/// <summary>
/// The <c>release</c> gate: a publish must not move a database to an older release. A publish reconciles whole
/// states, so an older one would revert every procedure, view and column changed since. The same release is a retry,
/// so a publish that failed part-way can be made again, but only from the same file.
/// </summary>
/// <remarks>
/// Releases are ordered only within the repository that made them. When the latest row is another repository's, the
/// database has moved. Nothing in the journal tells a return from a stale publish, so the request says which it is.
/// </remarks>
internal static class ReleaseOrdering
{
    public static (GateResult Gate, PriorRelease Prior) Evaluate(
        SqlDeploymentSettings settings, string where, ReleaseRequest request, string dacpacSha256, bool journal, IReadOnlyList<AppliedRelease> rows)
    {
        var (repository, release) = (request.Repository, request.Tag);
        string RepositoryOf(AppliedRelease row) => row.Repository ?? settings.Journal.RepositoryForUnnamedRows ?? repository;
        bool IsOwn(AppliedRelease row) => string.Equals(RepositoryOf(row), repository, StringComparison.OrdinalIgnoreCase);
        (GateResult, PriorRelease) Result(ReleaseOrder order, AppliedRelease? row, string message)
        {
            var prior = new PriorRelease
            {
                Order = order,
                Repository = row is null ? null : RepositoryOf(row),
                Release = row?.Release,
                AppliedAt = row?.AppliedAt,
                Message = message,
            };
            return (order is ReleaseOrder.Unordered or ReleaseOrder.Older or ReleaseOrder.MovedAway
                ? GateResult.Refuse("release", message)
                : GateResult.Pass("release", message), prior);
        }

        if (!journal || rows.Count is 0)
        {
            return Result(ReleaseOrder.First, null, journal
                ? $"No release was applied before: {settings.Journal.Releases} holds no row."
                : $"No release was applied before: the database has no {settings.Journal.Releases} yet.");
        }

        var latest = rows[0];
        var at = ReleaseJournal.Instant(latest.AppliedAt);
        if (!IsOwn(latest))
        {
            var other = RepositoryOf(latest);
            var applied = $"{latest.Release ?? "a row naming no release"} of {other} at {at}";
            if (rows.FirstOrDefault(IsOwn) is not { } own)
            {
                return Result(ReleaseOrder.MovedHere, latest,
                    $"{where} has applied no release of {repository}; it last applied {applied}. Releases are ordered only within one repository, so this first publish from {repository} is not compared with it.");
            }

            var since = $"{applied}, after {repository}'s last publish of it at {ReleaseJournal.Instant(own.AppliedAt)}";
            return string.Equals(other, request.ReturnedFrom, StringComparison.OrdinalIgnoreCase)
                ? Result(ReleaseOrder.MovedBack, latest,
                    $"{where} last applied {since}, and the request says it returns from {other}. Releases are ordered only within one repository, and {other}'s schema has replaced {repository}'s earlier ones, so this first publish since the return is not compared with them.")
                : Result(ReleaseOrder.MovedAway, latest,
                    $"Refusing {release}: {where} last applied {since}. The database has moved to {other}, which publishes it now. " +
                    (request.ReturnedFrom is { } returning ? $"The request says it returns from {returning}, not from {other}." : $"If it is returning to {repository}, say in the request that it returns from {other}."));
        }

        // A row can name no release, such as one that was added by hand. It says nothing about the release before it.
        if (rows.TakeWhile(IsOwn).FirstOrDefault(row => row.Release is { }) is not { Release: { } last } named)
        {
            return Result(ReleaseOrder.NoPriorRelease, latest,
                $"The latest row of {settings.Journal.Releases}, applied at {at}, names no release, and nor does any other since {repository} took the database over, so there is nothing to order against.");
        }

        latest = named;
        at = ReleaseJournal.Instant(latest.AppliedAt);
        if (last == release)
        {
            return latest.DacpacSha256 is { } file && !string.Equals(file, dacpacSha256, StringComparison.OrdinalIgnoreCase)
                ? Result(ReleaseOrder.Unordered, latest,
                    $"Refusing {release}: {where} applied {release} at {at} from a DACPAC with SHA-256 {file}, and this bundle's is {dacpacSha256}. A released bundle never changes, so one of them is not the release's file.")
                : Result(ReleaseOrder.Retry, latest, $"A retry: {where} last applied {release} too, at {at}.");
        }

        var prefix = settings.Bundle.TagPrefix;
        var candidate = ReleaseVersion.TryParseTag(release, prefix);
        var previous = ReleaseVersion.TryParseTag(last, prefix);
        return (candidate is null || previous is null ? null : (int?)candidate.CompareTo(previous)) switch
        {
            null or 0 => Result(ReleaseOrder.Unordered, latest,
                $"Refusing {release}: it cannot be ordered against {last}, the release {repository} last applied to {where} at {at}, so nothing says whether this publish would move the database backward."),
            < 0 => Result(ReleaseOrder.Older, latest,
                $"Refusing {release}: it is older than {last}, the release {repository} last applied to {where} at {at}. It would revert every procedure, view and column changed since. Publish {last} or later."),
            _ => Result(ReleaseOrder.Newer, latest, $"{release} follows {last}, the release {where} last applied, at {at}."),
        };
    }
}
