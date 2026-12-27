# Security policy

## Supported versions

Only the latest release is supported, as the [versioning policy](docs/versioning.md#version-numbers) says. Fixes go
into the next release. The maintainers can also [release a fix for an older line](docs/versioning.md#fix-an-older-line),
but do not promise one. To hear about new releases, watch this repository on GitHub.

## What to report

Report a problem in private if someone could use it to harm a program that uses a package, or the people who rely on that
program. Examples are:

- Input that makes a package use far more time or memory than its size explains, or that ends the process.
- Input that a package should treat as plain text, but that acts as SQL, a command or terminal control codes.
- A safeguard that gives the wrong answer, such as a check of a SQL deployment that permits a script that no one reviewed.
- A secret that a package writes to an error, a log or its output, where its documentation does not say that it can.
- A way for someone else to change a published package or the workflow that publishes it.

If a wrong result or another error has no effect on security, open a
[public issue](https://github.com/axiotypic/axiotypic-dotnet/issues/new/choose). If you are unsure, report it in
private.

## Report a problem

Do not open a public issue or pull request for a security problem. Report it in private on GitHub:

1. Sign in to GitHub and open the [private report form](https://github.com/axiotypic/axiotypic-dotnet/security/advisories/new).
2. Name the package and its version. Say what an attacker could do, and give the steps or code that show the problem.
3. Submit the report.

## What to expect

- **Who can read it.** Only you, the maintainers and the people that they add can read the report.
- **A reply within 7 days.** A maintainer aims to tell you by then that the report arrived, and may ask you questions. If
  you hear nothing, add a comment to the report.
- **No set time for a fix.** It depends on the problem. If the maintainers accept the report, they can prepare the fix in
  private with you. They can then publish an advisory that names the affected versions and the release with the fix.
- **Please keep it private** while the report is open. If you plan to publish your findings, say when in the report.
