// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Processes.Tests;

namespace Axiotypic.Engineering.Tests;

public sealed class CommandTests : IDisposable
{
    /// <summary>A global.json for an SDK that no machine has.</summary>
    public const string MissingSdk = """{ "sdk": { "version": "99.0.100", "rollForward": "disable" } }""";

    private readonly TemporaryDirectory _directory = new();

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData("<IsPackable>false</IsPackable>", false)]
    [InlineData("<IsPackable>true</IsPackable>", true)]
    [InlineData("", true)]
    public void ReadsIsPackableWithTheSdkOfTheCheckout(string property, bool isPackable)
    {
        _directory.Write("global.json", MissingSdk);
        var project = _directory.Write(
            "Sample.csproj", $"<Project><PropertyGroup>{property}</PropertyGroup></Project>");

        Assert.Equal(isPackable, Command.IsPackable(TemporaryDirectory.Source, project));
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void StopsAProgramAtTheLimit()
    {
        // The helper waits for a minute. On a busy runner a short command can finish before the timeout is observed.
        Assert.Throws<TimeoutException>(
            () => Command.Capture(TemporaryDirectory.Source.Root, TimeSpan.FromSeconds(1), TestProgram.FullPath, "wait"));
    }

    /// <summary>One command holds the feed's token, so no package from nuget.org can be part of its build.</summary>
    [Fact]
    public void RestoresNoPackagesForTheProjectThatHoldsTheToken()
    {
        using var assets = JsonDocument.Parse(File.ReadAllText(
            TemporaryDirectory.Source.PathTo("eng", "src", "Axiotypic.Engineering", "obj", "project.assets.json")));

        Assert.Empty(assets.RootElement.GetProperty("libraries").EnumerateObject());
    }
}
