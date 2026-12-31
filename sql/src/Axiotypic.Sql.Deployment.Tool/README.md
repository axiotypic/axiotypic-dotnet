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

### Report and publish

Use `--database-id` to identify the DACPAC in a release bundle and `--database-name` to name the database on the
server. Here the project builds `shop.dacpac` and the staging server hosts `Shop_Staging`. A report reads the
database and shows what a publish would change.

```shell
axiotypic-sql report --database-id shop --environment staging --dacpac shop.dacpac \
  --server sql.example.com --database-name Shop_Staging --azure-cli
```

Only a report on a release can be published. Supply its bundle, repository, release tag and commit together.
Read the commit from your repository. Omit `--dacpac`.

```shell
axiotypic-sql report --database-id shop --environment staging --output-directory review \
  --bundle bundle --repository example/shop --release v1.4.0 --commit "$COMMIT" \
  --server sql.example.com --database-name Shop_Staging --azure-cli
```

Wait for a permitted report and approval of `review/publish-script.sql` and `review/verdict.json`. Protect
the review directory against changes. Then run `publish` with a separate output directory. It repeats the
checks and compares the scripts.

```shell
axiotypic-sql publish --database-id shop --environment staging --reviewed review --output-directory publish \
  --bundle bundle --repository example/shop --release v1.4.0 --commit "$COMMIT" \
  --server sql.example.com --database-name Shop_Staging --azure-cli
```

### Check an upgrade

> **`upgrade-check` drops and recreates a database.** Run it on a development server. The database name is the
> database id followed by the suffix in `upgradeCheck.databaseSuffix`, which defaults to `-upgrade-check`.

Check that a DACPAC can be published over the release before it.

```shell
axiotypic-sql upgrade-check --database-id shop --environment staging \
  --previous previous/shop.dacpac --dacpac shop.dacpac --steps src/Shop.Database/deploy-steps \
  --server localhost --connection-string-env SHOP_SQL
```

When standard input and standard error are both connected to a terminal, the tool asks on standard error before
it contacts the server.

```text
Drop and recreate database 'shop-upgrade-check' on server 'localhost'? [y/N]
```

Check both names. Type `y` or `yes` in any letter case to continue. Pressing Enter, giving any other answer,
ending the input or pressing Ctrl+C stops the command with exit code 2.

If you redirect standard input or standard error, the tool cannot ask. It now requires `--yes` to proceed. Check
the server and database names before adding `--yes` to a script. Redirecting only standard output leaves the
question on the terminal. An explicit `--yes=false` always stops the command with exit code 2.

### Read the journals

List the recorded releases and once-only steps. The journals alone cannot tell you whether the current schema
matches the last recorded release.

```shell
axiotypic-sql status --server sql.example.com --database-name Shop_Staging --azure-cli
axiotypic-sql status --server sql.example.com --database-name Shop_Staging --azure-cli --output markdown > status.md
```

For `status`, `--output` (or `-o`) selects a format. The default, `text`, shows the latest five releases and five
steps. Use `markdown` for a pull request or `html` for a complete page. Both show times in UTC and list the newest
20 rows of each journal at a terminal. Pipe the output or save it to a file to include every row. Check the
server name, run URLs and login names before sharing the report.

Use `--output json` or `--json` to write both journals in full as JSON. If you give both options, they must agree.

### Files and options

`axiotypic-sql <command> --help` describes every option. An argument such as `@options.txt` reads more arguments
from a file. Use only trusted response files and settings, since they can choose the target and the program to run.

Use a separate output directory for each run you want to keep. A run can replace earlier results in its directory.
By default, `report` and `publish` use the database id and environment as one directory name. If the environment
contains a path separator or colon, supply `--output-directory` explicitly. For `report`, `publish` and `upgrade-check`,
`--database` and `--output` remain aliases for `--database-id` and `--output-directory`.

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
| 1 | Refused. The verdict says which gate or upgrade stage refused it and why. |
| 2 | Invalid command line, failed check, declined upgrade check or cancellation before the publish finishes. A publish verdict says how far it got. |

An upgrade check stopped at the question writes no summary or verdict. By default, `report`, `publish` and
`upgrade-check` end with a text summary. Each gate, stage and note has one line. Control characters in names appear
as escapes such as `\n`. A failure goes to standard error and starts with `Failure:`. The log can include scripts
and database values. Protect the logs and output directory.

The publish phase tells you how far the operation got. Once sqlpackage finishes publishing, the tool still confirms
and records the release after cancellation. If the tool cannot save the publish verdict, it warns on standard error
and keeps the publish exit code. Check the phase before trying again.

## Read a verdict from Python or R

Use `--json` with `report`, `publish` or `upgrade-check` to get one JSON verdict on standard output. Logs and
diagnostics go to standard error. The tool still writes its usual files. If saving a publish verdict fails, the
JSON on standard output includes `verdictWriteError`. If the command stops before it has a verdict, standard
output is empty. Check the exit code before using the result.

This Python example uses the standard library. It prints the reason for each refusal and keeps the tool's exit code.

```python
import json
import subprocess

result = subprocess.run(
    ["axiotypic-sql", "report", "--database-id", "shop", "--environment", "staging",
     "--dacpac", "shop.dacpac", "--server", "sql.example.com", "--database-name",
     "Shop_Staging", "--azure-cli", "--json"],
    stdout=subprocess.PIPE,
)
if result.stdout:
    verdict = json.loads(result.stdout)
    for gate in verdict["gates"]:
        if gate["outcome"] == "refused":
            print(gate["message"])
raise SystemExit(result.returncode)
```

In R, `error_on_status = FALSE` lets the script read the verdict on a refusal or failure.

```r
result <- processx::run(
  "axiotypic-sql",
  c("report", "--database-id", "shop", "--environment", "staging",
    "--dacpac", "shop.dacpac", "--server", "sql.example.com", "--database-name",
    "Shop_Staging", "--azure-cli", "--json"),
  error_on_status = FALSE
)
if (nzchar(result$stderr)) message(result$stderr)
if (nzchar(result$stdout)) {
  verdict <- jsonlite::fromJSON(result$stdout, simplifyVector = FALSE)
  for (gate in verdict$gates) {
    if (gate$outcome == "refused") message(gate$message)
  }
}
if (result$status != 0L) stop("Report exited with code ", result$status)
```

## Settings

`--settings <file>` reads the library's
[JSON settings](https://github.com/axiotypic/axiotypic-dotnet/blob/main/sql/src/Axiotypic.Sql.Deployment/README.md#settings)
for journal table names, environments and their profiles, bundle formats, and how to start sqlpackage.
