// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public sealed class ReleasePackagesTests : IDisposable
{
    private static readonly SamplePackage s_values = new("Axiotypic.Values");

    private static readonly string s_fontLicense =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Licenses", "DejaVuSans.txt"));

    /// <summary>One of the packages that state their license as a file.</summary>
    private static readonly SamplePackage s_font = new("Axiotypic.Typography.Fonts.DejaVuSans")
    {
        License = """<license type="file">LICENSE.txt</license>""",
        LicenseText = s_fontLicense,
    };

    private readonly TemporaryDirectory _directory = new();

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Fact]
    public void PutsEachPackageAfterItsDependencies()
    {
        var packages = Read(
            new("Axiotypic.Analysis") { Dependencies = [new("Axiotypic.Values", "1.0.0"), new("FSharp.Core", "11.0.100")] },
            s_values with { HasSymbols = true },
            new("Axiotypic.Collections"));

        Assert.Equal(
            ["Axiotypic.Collections", "Axiotypic.Values", "Axiotypic.Analysis"], packages.Select(package => package.Id));
        Assert.Equal(["Axiotypic.Values"], packages.Where(package => package.Symbols is not null).Select(package => package.Id));
    }

    [Fact]
    public void RejectsAnotherVersion()
    {
        Rejected.With("Axiotypic.Values has version 1.0.1, not 1.0.0.", () => Read(s_values with { Version = "1.0.1" }));
    }

    [Fact]
    public void RejectsADependencyThatIsNotInTheRelease()
    {
        Rejected.With(
            "Axiotypic.Analysis depends on Axiotypic.Values, which this release does not include.",
            () => Read(new SamplePackage("Axiotypic.Analysis") { Dependencies = [new("Axiotypic.Values", "1.0.0")] }));
    }

    [Fact]
    public void RejectsADependencyOnAnotherVersion()
    {
        Rejected.With(
            "Axiotypic.Analysis requires Axiotypic.Values 0.9.0, not 1.0.0.",
            () => Read(new("Axiotypic.Analysis") { Dependencies = [new("Axiotypic.Values", "0.9.0")] }, s_values));
    }

    [Fact]
    public void RejectsAPrereleaseDependencyOnlyInAStablePackage()
    {
        var package = s_values with { Dependencies = [new("Other.Library", "2.0.0-preview.3")] };

        Rejected.With("Stable package Axiotypic.Values depends on prerelease Other.Library", () => Read(package));
        Assert.Single(ReadVersion("1.0.0-preview.1", package with { Version = "1.0.0-preview.1" }));
    }

    [Fact]
    public void RequiresReleaseNotesOnlyInAStablePackage()
    {
        var package = s_values with { Notes = "" };

        Rejected.With("Missing release notes for Axiotypic.Values.", () => Read(package));
        Assert.Single(ReadVersion("1.0.0-rc.1", package with { Version = "1.0.0-rc.1" }));
    }

    [Fact]
    public void RejectsAnotherCommit()
    {
        Rejected.With("Axiotypic.Values was not built from", () => Read(s_values with { Commit = new('b', 40) }));
    }

    [Fact]
    public void AcceptsTheLicenseFileOfTheFontPackage()
    {
        Assert.Single(Read(s_font));
        Assert.Single(Read(s_font with { LicenseText = s_fontLicense.ReplaceLineEndings("\r\n") }));
    }

    [Fact]
    public void ChecksEachFontPackageAgainstItsOwnLicense()
    {
        const string id = "Axiotypic.Typography.Fonts.NotoSansMath";
        var license = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Licenses", "NotoSansMath.txt"));

        Assert.Single(Read(s_font with { Id = id, LicenseText = license }));
        Rejected.With($"{id} must state its license as one file", () => Read(s_font with { Id = id }));
        Rejected.With(
            "Axiotypic.Typography.Fonts.DejaVuSans must state its license as one file",
            () => Read(s_font with { LicenseText = license }));
    }

    [Fact]
    public void RejectsAnyOtherLicenseOfTheFontPackage()
    {
        const string reason = "Axiotypic.Typography.Fonts.DejaVuSans must state its license as one file";
        const string expression = """<license type="expression">MIT</license>""";

        Rejected.With(reason, () => Read(s_font with { LicenseText = null }));
        Rejected.With(reason, () => Read(s_font with { LicenseText = "" }));
        Rejected.With(reason, () => Read(s_font with { LicenseText = s_fontLicense.Replace("Arev", "Vera", StringComparison.Ordinal) }));
        Rejected.With(reason, () => Read(s_font with { License = "" }));
        Rejected.With(reason, () => Read(s_font with { License = expression }));
        Rejected.With(reason, () => Read(s_font with { License = """<license type="file">README.md</license>""" }));
        Rejected.With(reason, () => Read(s_font with { License = """<license type="expression">LICENSE.txt</license>""" }));
    }

    /// <summary>NuGet can restore either file, whatever the check reads.</summary>
    [Theory]
    [InlineData("license.txt")]
    [InlineData("LICENSE.txt")]
    public void RejectsASecondLicenseFileInTheFontPackage(string name)
    {
        Rejected.With(
            "Axiotypic.Typography.Fonts.DejaVuSans must state its license as one file",
            () => Read(s_font with { OtherFiles = [(name, "Wrong")] }));
        Rejected.With(
            "Axiotypic.Typography.Fonts.DejaVuSans must state its license as one file",
            () => Read(s_font with { LicenseText = "Wrong", OtherFiles = [(name, s_fontLicense)] }));
    }

    [Fact]
    public void RejectsALicenseFileWhoseNameHasAnotherCase()
    {
        Rejected.With(
            "Axiotypic.Typography.Fonts.DejaVuSans must state its license as one file",
            () => Read(s_font with { LicenseText = null, OtherFiles = [("license.txt", s_fontLicense)] }));
    }

    /// <summary>NuGet ignores the case of an id, so this is the same package.</summary>
    [Fact]
    public void ChecksTheFontPackageWhateverTheCaseOfItsId()
    {
        var font = s_font with { Id = "Axiotypic.Typography.fonts.DejaVuSans" };

        Assert.Single(Read(font));
        Rejected.With(
            "Axiotypic.Typography.fonts.DejaVuSans must state its license as one file",
            () => Read(font with { License = """<license type="expression">MIT</license>""", LicenseText = null }));
    }

    [Fact]
    public void RejectsALicenseFileInAnyOtherPackage()
    {
        Rejected.With(
            "Axiotypic.Typography must state the license expression MIT.",
            () => Read(s_font with { Id = "Axiotypic.Typography" }));
    }

    [Fact]
    public void RejectsAnotherOwnersPackage()
    {
        Rejected.With("Unexpected package Other.Library.", () => Read(new SamplePackage("Other.Library")));
    }

    [Fact]
    public void RejectsCircularDependencies()
    {
        Rejected.With(
            "Circular dependencies among Axiotypic.Collections, Axiotypic.Values.",
            () => Read(
                s_values with { Dependencies = [new("Axiotypic.Collections", "1.0.0")] },
                new("Axiotypic.Collections") { Dependencies = [new("Axiotypic.Values", "1.0.0")] }));
    }

    [Fact]
    public void RejectsAFileNameThatDoesNotMatchThePackage()
    {
        File.Move(s_values.Pack(_directory.Path), Path.Combine(_directory.Path, "Axiotypic.Values.nupkg"));

        Rejected.With("Unexpected file name Axiotypic.Values.nupkg.", () => ReadDirectory(_directory.Path, "1.0.0"));
    }

    [Fact]
    public void RejectsAnEmptyDirectory()
    {
        Rejected.With("No packages in", () => ReadDirectory(_directory.Path, "1.0.0"));
    }

    private IReadOnlyList<ReleasePackage> Read(params ReadOnlySpan<SamplePackage> packages)
    {
        return ReadVersion(SamplePackage.ReleaseVersion, packages);
    }

    private IReadOnlyList<ReleasePackage> ReadVersion(string version, params ReadOnlySpan<SamplePackage> packages)
    {
        var directory = Path.Combine(_directory.Path, Path.GetRandomFileName());
        foreach (var package in packages)
        {
            package.Pack(directory);
        }

        return ReadDirectory(directory, version);
    }

    private static IReadOnlyList<ReleasePackage> ReadDirectory(string directory, string version)
    {
        return ReleasePackages.Read(directory, version, SamplePackage.Repository, SamplePackage.ReleaseCommit);
    }
}
