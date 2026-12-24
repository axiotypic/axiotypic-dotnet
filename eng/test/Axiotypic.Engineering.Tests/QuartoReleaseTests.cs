// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public class QuartoReleaseTests
{
    [Theory]
    [InlineData("linux-x64", "linux-amd64.tar.gz")]
    [InlineData("linux-arm64", "linux-arm64.tar.gz")]
    [InlineData("osx-arm64", "macos.tar.gz")]
    [InlineData("win-arm64", "win.zip")]
    public void ChoosesTheArchiveForThePlatform(string runtime, string expected)
    {
        var (platform, checksum) = QuartoRelease.GetArchive(runtime);

        Assert.Equal(expected, platform);
        Assert.Equal(64, checksum.Length);
    }

    [Fact]
    public void RejectsAPlatformWithNoArchive()
    {
        Assert.Throws<InvalidDataException>(() => QuartoRelease.GetArchive("linux-musl-x64"));
    }

    [Fact]
    public void RejectsAnArchiveWithAnotherChecksum()
    {
        // The published SHA-256 checksum of no bytes.
        const string Empty = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

        QuartoRelease.Verify([], Empty);
        Assert.Throws<InvalidDataException>(() => QuartoRelease.Verify([0], Empty));
    }

    [Theory]
    [InlineData("ubuntu.26.10-x64", true, "linux-x64")]
    [InlineData("fedora.44-arm64", true, "linux-arm64")]
    [InlineData("linux-x64", true, "linux-x64")]
    [InlineData("linux-musl-x64", true, "linux-musl-x64")]
    [InlineData("alpine.3.23-x64", true, "alpine.3.23-x64")]
    [InlineData("osx-arm64", false, "osx-arm64")]
    public void ReadsTheNameThatALinuxDistributionGivesItsRuntime(string runtime, bool isLinux, string expected)
    {
        Assert.Equal(expected, QuartoRelease.GetPortable(runtime, isLinux));
    }
}
