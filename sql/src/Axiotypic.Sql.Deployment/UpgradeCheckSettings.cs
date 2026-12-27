// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>The upgrade check and its throwaway databases.</summary>
public sealed record UpgradeCheckSettings
{
    /// <summary>
    /// What a throwaway database's name ends with, after the database's id. <b>The check drops and recreates the
    /// database of that name.</b>
    /// </summary>
    public string DatabaseSuffix { get; init; } = "-upgrade-check";

    /// <summary>The name of the application lock that keeps two checks of one database apart. The database's name follows it.</summary>
    public string DatabaseLock { get; init; } = "axiotypic-sql-upgrade-check";

    /// <summary>
    /// The name of the mutex that keeps two installs on one server apart. A hash of the server's name follows it. With
    /// <c>Global\</c> in front it covers the whole machine, and without it only the current session. Each service and
    /// each Linux terminal has a session of its own. On Windows, a mutex of another account's may be closed to this one,
    /// which then keeps to its own session.
    /// </summary>
    public string ServerLock { get; init; } = MachineWide + "axiotypic-sql-install";

    internal const string MachineWide = @"Global\";

    /// <summary>
    /// Whether the check turns on the server's <c>contained database authentication</c> option when it is off. A
    /// partially contained database needs it.
    /// </summary>
    public bool EnableContainedAuthentication { get; init; }

    /// <summary>
    /// Columns a repeated publish may change, by name in any table, such as the time a seed last updated a row.
    /// </summary>
    public IReadOnlyList<string> IgnoredColumns { get; init; } = [];

    /// <summary>
    /// Values that satisfy the functions your check constraints call, by function name. The check uses them to
    /// generate a row for a table that needs one.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> ValidationFunctions { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

    internal void Validate()
    {
        SqlDeploymentSettings.Require(DatabaseSuffix.Trim().Length >= 3, "the throwaway database suffix must be at least three characters, because the check drops a database whose name ends with it.");
        SqlDeploymentSettings.Require(!IgnoredColumns.Any(string.IsNullOrWhiteSpace), "each ignored column needs a name.");
        SqlDeploymentSettings.Require(
            ValidationFunctions.All(pair => !string.IsNullOrWhiteSpace(pair.Key) && pair.Value is not null && pair.Value.All(value => value is not null)),
            "each validation function needs a name and a list of strings.");
        var serverLock = ServerLock.StartsWith(MachineWide, StringComparison.Ordinal) ? ServerLock[MachineWide.Length..] : ServerLock;
        SqlDeploymentSettings.Require(!string.IsNullOrWhiteSpace(DatabaseLock) && !string.IsNullOrWhiteSpace(serverLock), "both upgrade check locks need a name.");
        SqlDeploymentSettings.Require(serverLock.IndexOfAny(['\\', '/']) < 0, $"the server lock's name holds no slash, except for {MachineWide} at its start.");
    }
}
