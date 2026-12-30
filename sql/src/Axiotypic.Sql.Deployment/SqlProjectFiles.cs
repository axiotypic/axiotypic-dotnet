// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Checks the once-only steps and the refactor log beside a SQL project, and writes step files. Each mistake it looks
/// for builds without a warning and then does nothing, or the wrong thing, in a publish.
/// </summary>
/// <param name="settings">The settings the project is deployed with.</param>
public sealed class SqlProjectFiles(SqlDeploymentSettings settings)
{
    private readonly StepWrapper _wrapper = new(Validated(settings).Steps, settings.Journal);

    /// <summary>
    /// Checks a project's step files and refactor log. Given the DACPAC built from the project, it also checks that
    /// the refactor log reached it and names what the model has, and that it declares the variable and the journal that
    /// steps use.
    /// </summary>
    /// <remarks>
    /// Reads explicit project items in order, including wildcards, exclusions and removals. It does not evaluate
    /// MSBuild properties, conditions, targets or imports.
    /// </remarks>
    /// <param name="projectFile">The <c>.sqlproj</c> file.</param>
    /// <param name="dacpacPath">The DACPAC built from it, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Each problem found. Empty when there is none.</returns>
    /// <exception cref="SqlDeploymentException">The project or the DACPAC is missing or cannot be read.</exception>
    public async Task<IReadOnlyList<SqlProjectProblem>> CheckAsync(string projectFile, string? dacpacPath = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectFile);
        var full = Path.GetFullPath(projectFile);
        if (!File.Exists(full))
        {
            throw new SqlDeploymentException($"No SQL project at {full}.");
        }

        var dacpac = dacpacPath is null ? null : await Dacpac.OpenAsync(Path.GetFullPath(dacpacPath), cancellationToken).ConfigureAwait(false);
        var problems = new List<SqlProjectProblem>();
        OnceOnlyStepChecks.Run(settings, _wrapper, full, problems);
        RefactorLogs.CheckProject(full, dacpac, problems);
        foreach (var problem in dacpac is null ? [] : (string?[])[SqlPackage.VersionVariableProblem(dacpac), OnceOnlySteps.Problem(dacpac, settings.Journal)])
        {
            if (problem is { })
            {
                problems.Add(new SqlProjectProblem(dacpac!.FileName, problem));
            }
        }

        return problems;
    }

    /// <summary>
    /// The text of a once-only step's file. Save it as <c>&lt;side&gt;/&lt;id&gt;.sql</c> in the step directory, add it
    /// to the project as a <c>None</c> item, and include it from the side's deployment script. The project must declare
    /// the SQLCMD variable <c>DacVersion</c>, which the step journals.
    /// </summary>
    /// <param name="id">The step's id: a lower-case <c>yyyymmdd_snake_case_name</c>.</param>
    /// <param name="side">When it runs.</param>
    /// <param name="body">The statements to run once. They must do nothing to an empty database.</param>
    /// <param name="comment">What the step does and why. It becomes the file's header comment.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="side"/> is not a defined <see cref="StepSide"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The id is not valid, or the body is empty, is not one batch of T-SQL or returns before its end. Or a literal or
    /// quoted name in the body runs over a line break. The file indents each line of the body, which would add spaces to
    /// that text.
    /// </exception>
    public string CreateStep(string id, StepSide side, string body, string comment = "")
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        ArgumentNullException.ThrowIfNull(comment);
        ThrowIfInvalidId(id);
        if (StepWrapper.LineInsideLiteral(body) is { } line)
        {
            throw new ArgumentException(
                $"Line {line} of the body starts inside a literal or a quoted name, and the file's indentation would change that text. Write it on one line, with a line break as ' + char(10) + '.", nameof(body));
        }

        var step = _wrapper.Generate(id, side, body, comment);
        try
        {
            return OnceOnlySteps.Analyze(step, "the step's file").EarlyReturn is { } problem
                ? throw new ArgumentException($"The body is not fit for a step: {problem}", nameof(body))
                : step;
        }
        catch (SqlDeploymentException exception)
        {
            throw new ArgumentException($"The body is not one batch of T-SQL: {exception.Message}", nameof(body), exception);
        }
    }

    /// <summary>
    /// A step file's text with its wrapper and hash generated again, for after an edit to its comment or body.
    /// </summary>
    /// <param name="id">The step's id.</param>
    /// <param name="side">When it runs.</param>
    /// <param name="stepText">The file's text.</param>
    /// <exception cref="ArgumentException">The id is not valid.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="side"/> is not a defined <see cref="StepSide"/>.</exception>
    /// <exception cref="SqlDeploymentException">The file is not a step, so its comment and body cannot be found.</exception>
    public string RegenerateStep(string id, StepSide side, string stepText)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(stepText);
        ThrowIfInvalidId(id);

        // The body comes out of the file's indentation and goes back into it, so a literal over two lines keeps its text.
        var (comment, body) = _wrapper.ReadAuthored(stepText);
        return _wrapper.Generate(id, side, body, comment);
    }

    private static void ThrowIfInvalidId(string id)
    {
        if (!OnceOnlySteps.IsValidId(id))
        {
            throw new ArgumentException($"'{id}' is not {OnceOnlySteps.IdRule}.", nameof(id));
        }
    }

    private static SqlDeploymentSettings Validated(SqlDeploymentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        return settings;
    }
}
