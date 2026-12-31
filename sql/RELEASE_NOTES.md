# SQL release notes

## Next release

### Update callers of the deployment library

Rebuild callers and update named arguments. The database id selects a project in a bundle. The database name
selects the target on SQL Server. For example, `shop.dacpac` can deploy to `Shop_Staging`.

| Type | Previous member | New member |
| --- | --- | --- |
| `ReportRequest`, `PublishRequest`, `UpgradeCheckRequest`, `DeploymentVerdict` | `Database` | `DatabaseId` |
| `SqlServerTarget` | `Database`, constructor argument `database` | `DatabaseName`, argument `databaseName` |
| `ReleaseSection`, `PriorRelease`, `AppliedRelease` | `Release` | `Tag` |
| `EnvironmentSettings` | `ReportProfile` | `UpgradeComparisonProfile` |
| `DeploymentVerdict` | `SqlpackageVersion` | `SqlPackageVersion` |
| `DataLossIssue` | `Authorizable` | `CanBeAuthorized` |
| `ReportOperation` | `Destructive` | `IsDestructive` |
| `UpgradeCheckSection` | `Seed` | `SeedingResults` |

The `AppliedRelease` and `ReportOperation` constructor and `Deconstruct` parameters follow the new member names.
Settings, verdicts and journal reports keep their existing JSON names. In settings, `reportProfile` applies to the
upgrade comparison. The report you review and the publish both use `publishProfile`.

Use `new SqlDeployer()` for the defaults. Use `ReportRequest.ForRelease` for a review or `ReportRequest.ForDacpac`
for a preview. The deployer copies settings when constructed. It treats environment names as case-sensitive,
even if the supplied dictionary ignored case. Invalid arguments now throw before the run replaces any files.
Prior cancellation leaves the output directory intact, including for publishes.

`DeploymentVerdict` adds `IsPermitted`, `GetRefusalReasons()`, `EnsurePermitted()` and `JsonTypeInfo`. If
`EnsurePermitted()` throws, `SqlDeploymentException.Verdict` holds the result. A publish that could not save its
verdict reports `VerdictWriteError` independently of its outcome. Check the phase before retrying a publish.
See the [deployment examples](src/Axiotypic.Sql.Deployment/README.md#report-review-publish).

### Update deployment scripts

When standard input and standard error are both connected to a terminal, `axiotypic-sql upgrade-check` now asks
before it drops and recreates a database. The question names the server and the database, including the configured
suffix. Answer `y` or `yes` to proceed, or pass `--yes` to skip the question. Declining or pressing Ctrl+C at the
question exits with code 2 before the tool contacts the server.

Scripts that redirect standard input or standard error must pass `--yes` or the command exits with code 2.
Use a development server. See the [upgrade check example](src/Axiotypic.Sql.Deployment.Tool/README.md#commands).

Use `--database-id` and `--output-directory` on `report`, `publish` and `upgrade-check`. The older `--database`
and `--output` spellings still work. Use `--json` to write a single result to standard output and send logs to
standard error. For `status`, `--output` still selects a format and `--json` selects JSON.

### SQL project and deployment checks

- `report` requires either a DACPAC or a complete release before it clears the output directory. Blank options
  cannot supply either source.
- A publish refuses to replace its reviewed directory, including through a directory link. A return from another
  repository needs a report that reviewed the return from that repository.
- Project checks honor item removals outside MSBuild targets. Rename checks distinguish columns from indexes and
  tables from user-defined types that share a name.
- A once-only step cannot share a batch with another step id or declare its hash twice.
- The publisher rejects generated columns that a journal insert must write. Release manifests reject
  duplicate step ids within a database and invalid step sides.
- Upgrade checks skip external tables and use complete parent keys when seeding required foreign keys.

### EF Core model comparison

Use `SqlProjectComparisonOptions.Strict` to fail on every difference the comparison detects. The defaults still
report four rules without failing. `Differences` includes all detected differences, even accepted ones.
`SqlProjectMismatchException.Comparison` gives callers the full result when `ThrowIfDifferent()` throws.
Both `CreateFromStream` overloads leave the stream open.

Foreign key names now include the referenced columns. An older short name still works when it identifies one
relationship for that rule. If several match, the comparison fails and lists the entry in `Ambiguous`. Replace it
with the full `ObjectName` of each relationship you intend to accept. See the
[comparison examples](src/Axiotypic.Sql.EntityFrameworkCore.Testing/README.md).

Excluding a relationship from migrations no longer makes an unrelated SQL foreign key on the same columns fail the
comparison. Conflicting delete actions on the same relationship are reported in either declaration order.
The DACPAC reader rejects duplicate primary keys, empty or repeated key columns, incomplete foreign key pairs,
unknown delete actions and invalid Boolean flags.
