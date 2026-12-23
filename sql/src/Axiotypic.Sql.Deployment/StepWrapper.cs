// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The generated wrapper around a once-only step's body. The guard, the transaction, the rollback, the journal row and
/// the hash are all generated from the author's comment and body, so a check can compare a file with what
/// <see cref="Generate"/> writes for them and find any edit to the rest.
/// </summary>
internal sealed class StepWrapper(StepSettings settings, JournalSettings journal)
{
    private const string BodyIndent = "        ";

    // The journal's table is missing only until the publish that creates it. Nothing that runs before then can be recorded.
    private string PreProbe(string id) => $"""


        declare @step_journaled bit = 0;

        if object_id('{journal.Steps}') is not null
        begin
            exec sp_executesql
                N'select @found = case when exists (select 1 from {journal.Steps} where step_id = @id) then 1 else 0 end;',
                N'@id varchar(128), @found bit output',
                @id = @step_id, @found = @step_journaled output;
        end;
        else if {SkippedSteps.HasRows}
        begin;
            throw 50000, 'Step {id} runs before the schema changes, and this database has no {journal.Steps} to record it in. Publish a release that adds the journal first.', 1;
        end;
        else
        begin
            -- An empty database has nothing to change. The publish records the step once the journal is there.
            set @step_journaled = 1;
        end;
        """;

    // Without the transaction, the journal row would commit although the change was rolled back, and the step would never
    // run again.
    private static string TransactionCheck(string id) => $"""
                if @@trancount <> 1
                begin;
                    throw 50000, 'Step {id} ended the transaction that it runs in, or began one and left it open.', 1;
                end;


        """;

    private string PreJournal => $"""
                exec sp_executesql
                    N'insert into {journal.Steps} (step_id, side, dacpac_version, script_hash)
                      values (@id, @side, @version, @hash);',
                    N'@id varchar(128), @side varchar(4), @version varchar(64), @hash char(64)',
                    @id = @step_id, @side = @step_side, @version = @step_version, @hash = @step_hash;
        """;

    private string PostJournal => $"""
                insert into {journal.Steps} (step_id, side, dacpac_version, script_hash)
                values (@step_id, @step_side, @step_version, @step_hash);
        """;

    private const string Tail = """


                commit transaction;
            end try
            begin catch
                if @@trancount > 0
                begin
                    rollback transaction;
                end;
                throw;
            end catch;
        end;
        go

        """;

    /// <summary>
    /// A step file's whole text, with LF line endings: the wrapper around <paramref name="body"/>. The id must be
    /// valid (<see cref="OnceOnlySteps.IsValidId"/>).
    /// </summary>
    public string Generate(string id, StepSide side, string body, string comment)
    {
        var pre = side is StepSide.Pre;
        var normalized = Lf(body);
        var indentedBody = string.Join('\n', normalized.TrimEnd('\n').Split('\n').Select(line => HasText(line) ? BodyIndent + line : line));

        // The hash covers the body as it stands between the markers, indentation included.
        var hash = OnceOnlySteps.BodyHash($"{OnceOnlySteps.BodyBegin}\n{indentedBody}\n{BodyIndent}{OnceOnlySteps.BodyEnd}", id);
        var authored = comment.Length > 0
            ? comment
            : settings.DefaultComment.Replace("{id}", id, StringComparison.Ordinal).Replace("{side}", side.Name(), StringComparison.Ordinal);
        var header = string.Join('\n', Lf(authored).Split('\n').Select(line => $"-- {line}".TrimEnd()));
        var guard = pre ? "if @step_journaled = 0" : $"if not exists (select 1 from {journal.Steps} where step_id = @step_id)";

        var text = new StringBuilder()
            .Append(Preamble)
            .Append(header).Append('\n')
            .Append(settings.Rules).Append(pre && settings.PreStepRules.Length > 0 ? "\n" + settings.PreStepRules : "").Append('\n')
            .Append("declare @step_id varchar(128) = '").Append(id).Append("';\n")
            .Append("declare @step_side varchar(4) = '").Append(side.Name()).Append("';\n")
            .Append("declare @step_version varchar(64) = coalesce(nullif('$(DacVersion)', ''), '0.0.0.0');\n")
            .Append(settings.HashComment.Length > 0 ? settings.HashComment + "\n" : "")
            .Append("declare @step_hash char(64) = '").Append(hash).Append("';")
            .Append(pre ? PreProbe(id) : "").Append("\n\n")
            .Append(guard).Append('\n')
            .Append("begin\n    begin try\n        begin transaction;\n\n")
            .Append(BodyIndent).Append(OnceOnlySteps.BodyBegin).Append('\n')
            .Append(indentedBody).Append('\n')
            .Append(BodyIndent).Append(OnceOnlySteps.BodyEnd).Append("\n\n")
            .Append(TransactionCheck(id))
            .Append(pre ? PreJournal : PostJournal)
            .Append(Tail);
        return Lf(text.ToString());
    }

    /// <summary>
    /// The number of the first line of <paramref name="body"/> that starts inside a literal or a quoted name, or
    /// <see langword="null"/>. <see cref="Generate"/> indents each line, and so would change its text.
    /// </summary>
    public static int? LineInsideLiteral(string body)
    {
        var state = default(SqlCmdLineState);
        var number = 0;
        foreach (var line in Lf(body).TrimEnd('\n').Split('\n'))
        {
            number++;
            if (state.Quote is not '\0')
            {
                return number;
            }

            state = state.After(line);
        }

        return null;
    }

    /// <summary>The author's comment and body, read back out of a step file.</summary>
    /// <exception cref="SqlDeploymentException">The wrapper is not one this class writes, so they cannot be told apart from it.</exception>
    public (string Comment, string Body) ReadAuthored(string stepText)
    {
        var normalized = Lf(stepText);
        var preamble = Preamble;
        if (!normalized.StartsWith(preamble, StringComparison.Ordinal))
        {
            throw new SqlDeploymentException("the file does not open with the settings' file header.");
        }

        var rulesAt = normalized.IndexOf("\n" + Lf(settings.Rules), preamble.Length, StringComparison.Ordinal);
        if (rulesAt < 0)
        {
            throw new SqlDeploymentException("the file does not carry the settings' step rules, which mark where the author's comment ends.");
        }

        var header = new List<string>();
        foreach (var line in normalized[preamble.Length..rulesAt].Split('\n'))
        {
            header.Add(line == "--"
                ? ""
                : line.StartsWith("-- ", StringComparison.Ordinal)
                    ? line[3..]
                    : throw new SqlDeploymentException($"the header line '{line}' is not a comment."));
        }

        var lines = normalized.Split('\n');
        var beginAt = Array.FindIndex(lines, line => line.Trim() == OnceOnlySteps.BodyBegin);
        var endAt = beginAt < 0 ? -1 : Array.FindIndex(lines, beginAt + 1, line => line.Trim() == OnceOnlySteps.BodyEnd);
        if (beginAt < 0 || endAt < 0)
        {
            throw new SqlDeploymentException($"the step-body markers ('{OnceOnlySteps.BodyBegin}' then '{OnceOnlySteps.BodyEnd}') are missing or out of order.");
        }

        var body = new List<string>();
        foreach (var line in lines[(beginAt + 1)..endAt])
        {
            body.Add(!HasText(line)
                ? line
                : line.StartsWith(BodyIndent, StringComparison.Ordinal)
                    ? line[BodyIndent.Length..]
                    : throw new SqlDeploymentException($"the body line '{line}' is not indented by {BodyIndent.Length} spaces."));
        }

        var joined = string.Join('\n', body);
        return HasText(joined) ? (string.Join('\n', header), joined) : throw new SqlDeploymentException("the step has no body between its markers.");
    }

    private string Preamble => settings.FileHeader.Length > 0 ? Lf(settings.FileHeader).TrimEnd('\n') + "\n\n" : "";

    // A checkout with CRLF line endings gives the literals above CRLF too.
    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static bool HasText(string text) => text.Any(character => !char.IsWhiteSpace(character));
}
