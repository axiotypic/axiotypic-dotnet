# Contribute a change

This guide takes you from a ready task to a merged pull request. The [README](README.md) holds the commands, and the
[tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) holds the rules for tasks and pull requests.
Read both before you start. [AGENTS.md](AGENTS.md) is a short list of the repository's rules.

To report a security problem, follow the [security policy](SECURITY.md) and do not open an issue.

## 1. Find a task

Open the list of ready tasks under "Find work" in the
[tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32). Choose one with no assignee. Read the issue
and the plan that it links.

If no issue covers your idea, propose it with the
[task form](https://github.com/axiotypic/axiotypic-dotnet/issues/new?template=task.yml).

## 2. Assign it

Assign the issue to yourself. GitHub allows this only for people with access to the repository. If you have none, ask for
the task in a comment, and wait until a maintainer assigns it to you.

## 3. Agree on the check

Read "Done when" in the issue. Say in a comment that you accept it, or propose a change and give the reason. Agree on it
with the owner of the stream before you start. The issue links its stream, and the stream's issue names the owner.

## 4. Create a branch

If you cannot push to this repository, fork it first and clone your fork. Start a new branch from the latest `main` of
this repository:

```shell
git fetch https://github.com/axiotypic/axiotypic-dotnet.git main
git switch --create <branch> FETCH_HEAD
```

## 5. Build and test

1. Install the .NET SDK, then [build and test](README.md#build-and-test) the solution before you change anything. If it
   fails, you then know that your change is not the cause.
2. Make the change, only in the directories that the issue names. While you work, run the
   [fast tests](README.md#run-the-fast-tests-while-you-work) of the family.
3. If you change a public API, [record it](README.md#public-api-baselines).
4. Build and test the whole solution again.

## 6. Format and lint

Format C# and F# with the commands in the [rules](README.md#rules). Then
[check spelling and lint](README.md#check-spelling-and-lint), which needs a few more tools.

Commit the result. The [versioning policy](docs/versioning.md#version-numbers) shows how a commit's type sets the next
version.

## 7. Open a draft

Push your branch and open a draft pull request against `main`. The "Rules for every pull request" in the
[tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) say how to write its title. The description
starts from a template. Fill in every section.

CI then runs the checks. If this is your first pull request here, a maintainer may have to approve the run. Fix each
check that fails.

## 8. Ask for review

1. When the checks pass, mark the pull request as ready for review.
2. Request a review from the owner of the stream. If you cannot request one, ask in a comment that mentions the owner. A
   change to a [shared file](docs/workplan.md#files-that-several-streams-change) also needs a review from the integrator.
3. Answer each comment, and resolve its conversation when it is settled. GitHub blocks the merge while one is open.
4. When the review is complete, someone with write access merges the pull request.

`Closes` in the description closes the issue at the merge. If the issue needs more pull requests, go back to step 4.
