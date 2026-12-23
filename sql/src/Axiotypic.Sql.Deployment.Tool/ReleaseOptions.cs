// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary>The options that name a release and its bundle.</summary>
internal sealed class ReleaseOptions(bool required)
{
    private readonly Option<string?> _bundle = new("--bundle") { Description = "The directory of the release's bundle: its manifest and DACPACs.", Required = required };
    private readonly Option<string?> _repository = new("--repository") { Description = "The repository that made the release, such as owner/name.", Required = required };
    private readonly Option<string?> _release = new("--release") { Description = "The release's tag.", Required = required };
    private readonly Option<string?> _commit = new("--commit") { Description = "The full id of the commit that the tag names, read from your own repository and not from the bundle.", Required = required };
    private readonly Option<string?> _returnedFrom = new("--returned-from") { Description = "The repository that published the database last, when it is returning from there to this one." };

    public void AddTo(Command command)
    {
        Option<string?>[] options = [_bundle, _repository, _release, _commit, _returnedFrom];
        foreach (var option in options)
        {
            command.Options.Add(option);
        }

        command.Validators.Add(result =>
        {
            // The value of an option that did not parse cannot be read here. Its own error is reported.
            var given = options.Where(option => result.GetResult(option) is { }).ToList();
            var missing = options.SkipLast(1).Except(given).ToList();
            if (!required && given.Count > 0 && missing.Count > 0)
            {
                result.AddError($"A release also needs {string.Join(", ", missing.Select(option => option.Name))}.");
            }
        });
    }

    public ReleaseRequest? Read(ParseResult parsed) => parsed.GetValue(_bundle) is not { } bundle ? null : new ReleaseRequest
    {
        BundleDirectory = bundle,
        Repository = parsed.GetValue(_repository)!,
        Tag = parsed.GetValue(_release)!,
        Commit = parsed.GetValue(_commit)!,
        ReturnedFrom = parsed.GetValue(_returnedFrom),
    };
}
