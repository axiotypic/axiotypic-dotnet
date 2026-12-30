// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary>The options that name a release and its bundle.</summary>
internal sealed class ReleaseOptions(Option<string?>? dacpac = null)
{
    private readonly Option<string?> _bundle = new("--bundle") { Description = "The directory of the release's bundle: its manifest and DACPACs.", Required = dacpac is null };
    private readonly Option<string?> _repository = new("--repository") { Description = "The repository that made the release, such as owner/name.", Required = dacpac is null };
    private readonly Option<string?> _release = new("--release") { Description = "The release's tag.", Required = dacpac is null };
    private readonly Option<string?> _commit = new("--commit") { Description = "The full id of the commit that the tag names, read from your own repository and not from the bundle.", Required = dacpac is null };
    private readonly Option<string?> _returnedFrom = new("--returned-from") { Description = "The repository that published the database last, when it is returning from there to this one." };

    public void AddTo(Command command)
    {
        Option<string?>[] options = [_bundle, _repository, _release, _commit, _returnedFrom];
        foreach (var option in options)
        {
            RequireValue(option);
            command.Options.Add(option);
        }

        if (dacpac is null)
        {
            return;
        }

        RequireValue(dacpac);
        command.Validators.Add(result =>
        {
            // Check presence alone. An option with a missing or repeated value reports its own error.
            var hasRelease = options.Any(option => result.GetResult(option) is not null);
            if (hasRelease == (result.GetResult(dacpac) is not null))
            {
                result.AddError($"Give either {dacpac.Name} or a release with {_bundle.Name}.");
            }
            else if (hasRelease)
            {
                var missing = options.SkipLast(1).Where(option => result.GetResult(option) is null).Select(option => option.Name).ToList();
                if (missing.Count > 0)
                {
                    result.AddError($"A release also needs {string.Join(", ", missing)}.");
                }
            }
        });
    }

    // A quoted empty argument counts as a token. Reject it before a run can replace an earlier report.
    private static void RequireValue(Option<string?> option) => option.Validators.Add(result =>
    {
        if (result.Tokens is [{ Value: var value }] && string.IsNullOrWhiteSpace(value))
        {
            result.AddError($"{option.Name} needs a nonblank value.");
        }
    });

    public ReleaseRequest? Read(ParseResult parsed) => parsed.GetValue(_bundle) is not { } bundle ? null : new ReleaseRequest
    {
        BundleDirectory = bundle,
        Repository = parsed.GetValue(_repository)!,
        Tag = parsed.GetValue(_release)!,
        Commit = parsed.GetValue(_commit)!,
        ReturnedFrom = parsed.GetValue(_returnedFrom),
    };
}
