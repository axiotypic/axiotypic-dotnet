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
