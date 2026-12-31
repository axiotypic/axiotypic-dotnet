// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes.Tests;

public sealed class TestDirectoryTests
{
    [Fact]
    public void AFileThatIsStillOpenIsDeletedLater()
    {
        var failures = new Queue<Exception>([new UnauthorizedAccessException(), new IOException()]);
        var isDeleted = false;
        TestDirectory.Delete(() => isDeleted = failures.TryDequeue(out var failure) ? throw failure : true, TimeSpan.FromMinutes(1));
        Assert.True(isDeleted);
        Assert.Empty(failures);
    }

    [Fact]
    public void AFileThatIsOpenAtTheLimitIsReported()
    {
        var failure = new UnauthorizedAccessException();
        var tries = 0;
        var thrown = Assert.Throws<UnauthorizedAccessException>(() => TestDirectory.Delete(() =>
        {
            // A second try returns, so that this test fails and does not run forever.
            if (++tries is 1)
            {
                throw failure;
            }
        }, TimeSpan.Zero));
        Assert.Same(failure, thrown);
        Assert.Equal(1, tries);
    }

    [Fact]
    public void AnotherFaultIsReportedAtOnce()
    {
        var tries = 0;
        Assert.Throws<InvalidOperationException>(() => TestDirectory.Delete(() =>
        {
            tries++;
            throw new InvalidOperationException();
        }, TimeSpan.FromMinutes(1)));
        Assert.Equal(1, tries);
    }

    [Fact]
    public void DisposeTriesAgain()
    {
        var tries = 0;
        string path;
        using (var directory = new TestDirectory(info =>
        {
            if (++tries is 1)
            {
                throw new UnauthorizedAccessException();
            }

            info.Delete(recursive: true);
        }))
        {
            path = directory.FullName;
        }

        Assert.Equal(2, tries);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public void ADirectoryIsDeletedWithItsFiles()
    {
        string path;
        using (var directory = new TestDirectory())
        {
            path = directory.FullName;
            directory.AddProgram("program");
            Assert.True(Directory.Exists(path));
        }

        Assert.False(Directory.Exists(path));
    }
}
