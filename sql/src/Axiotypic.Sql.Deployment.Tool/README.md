# Axiotypic.Sql.Deployment.Tool

Review and publish SQL Server DACPACs from the command line. The tool checks for data loss and older releases,
compares the publish script with the one you reviewed, and records each release in the database. The
[`Axiotypic.Sql.Deployment`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/sql/src/Axiotypic.Sql.Deployment/README.md)
library describes each refusal, the journal, release bundles and the settings file.

Install the package from the Axiotypic feed on feedz.io. The command is `axiotypic-sql`. It needs the .NET 11 runtime
and [sqlpackage](https://learn.microsoft.com/sql/tools/sqlpackage/sqlpackage-download) on the path.

## Enable tab completion

Follow the [CommandLine setup](https://github.com/axiotypic/axiotypic-dotnet/blob/main/commandline/src/Axiotypic.CommandLine/README.md#enable-tab-completion)
for Bash, Zsh or PowerShell. Check that `dotnet-suggest list` includes `axiotypic-sql`, then restart the shell.
Type `axiotypic-sql upg` and press Tab to complete `upgrade-check`. Pressing Tab leaves the database untouched.

## Commands

See what a DACPAC would do to a database, without changing it:

```shell
axiotypic-sql report --database shop --environment production --dacpac shop.dacpac \
  --server sql.example.com --database-name shop --azure-cli
```

For a release, supply the bundle, repository, release tag and commit together. Omit `--dacpac`. Review the script
and verdict before you run `publish`, which repeats the checks and compares the scripts.

```shell
axiotypic-sql report --database shop --environment production --output review \
  --bundle bundle --repository example/shop --release v1.4.0 --commit "$COMMIT" \
  --server sql.example.com --database-name shop --azure-cli

axiotypic-sql publish --database shop --environment production --reviewed review --output publish \
  --bundle bundle --repository example/shop --release v1.4.0 --commit "$COMMIT" \
  --server sql.example.com --database-name shop --azure-cli
```

Check that a DACPAC can be published over the release before it:

```shell
axiotypic-sql upgrade-check --database shop --environment production \
  --previous previous/shop.dacpac --dacpac shop.dacpac --steps src/Shop.Database/deploy-steps \
  --server localhost --connection-string-env SHOP_SQL
```

> **Warning:** `upgrade-check` drops and recreates a database. Run it on a development server. Its name is the
> database id followed by the suffix in `upgradeCheck.databaseSuffix`, which defaults to `-upgrade-check`.
> If you redirect standard input or standard error, the check proceeds without asking, even without `--yes`.

When standard input and standard error are both connected to a terminal, the tool asks on standard error before
it contacts the server.

```text
Drop and recreate database 'shop-upgrade-check' on server 'localhost'? [y/N]
```

Check both names. Type `y` or `yes` in any letter case to continue. Pressing Enter, giving any other answer,
ending the input or pressing Ctrl+C stops the command with exit code 2. Add `--yes` to proceed without asking.
An explicit `--yes=false` stops the command with exit code 2, even if you redirect standard input or standard
error. Redirecting only standard output still leaves the question on the terminal.

List the releases and once-only steps that a database has applied:

```shell
axiotypic-sql status --server sql.example.com --database-name shop --azure-cli
axiotypic-sql status --server sql.example.com --database-name shop --azure-cli --output markdown > status.md
```

For `status`, `--output` (or `-o`) selects a format. The default, `text`, shows the latest five releases and five
steps. Use `markdown` for a pull request or `html` for a complete page. Both show times in UTC and list the newest
20 rows of each journal at a terminal. Pipe the output or save it to a file to include every row. Check the
server name, run URLs and login names before sharing the report.

Use `--output json` or `--json` to write both journals in full as JSON. If you give both options, they must agree.

`axiotypic-sql <command> --help` describes every option. An argument such as `@options.txt` reads more arguments
from a file. Use only trusted response files and settings, since they can choose the target and the program to run.

Use a separate output directory for each run you want to keep. A run can replace earlier results in its directory.
By default, `report` and `publish` use the database id and environment as one directory name. If the environment
contains a path separator or colon, supply `--output` explicitly.

## Sign in

Choose one sign-in method. Pass the name of an environment variable for a connection string or token.
With `--azure-cli`, the tool requests a token from the Azure CLI before each action.

| Option | Signs in with |
| --- | --- |
| `--connection-string-env <name>` | The credentials and options of a connection string. Its server, database and failover partner are not used. One that signs in with Microsoft Entra is refused, so use another option for that. |
| `--access-token-env <name>` | A Microsoft Entra access token. |
| `--azure-cli` | The Azure CLI's current account. |

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Permitted, or published and recorded. |
| 1 | Refused. The output and `verdict.json` say which check refused it and why. |
| 2 | Invalid command line, failed check, declined upgrade check or cancellation before the publish finishes. A publish verdict says how far it got. |

An upgrade check stopped at the question writes no summary or verdict. Completed runs of `report`, `publish` and
`upgrade-check` end with a summary. Each gate, stage and note has one line. Control characters in names appear as
escapes such as `\n`. A verdict's failure goes to standard error and starts with `Failure:`. Earlier output from
sqlpackage can include scripts and database values. Protect the logs and output directory. For automation, read the
exit code and `verdict.json` when available. Once sqlpackage finishes publishing, the tool still confirms and
records the release after cancellation. A publish can finish even if its verdict cannot be saved.

## Settings

`--settings <file>` reads the library's
[JSON settings](https://github.com/axiotypic/axiotypic-dotnet/blob/main/sql/src/Axiotypic.Sql.Deployment/README.md#settings):
journal table names, environments and their profiles, bundle formats, and how to start sqlpackage.
