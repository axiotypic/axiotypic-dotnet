// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes.Tests;

public sealed class ProcessStartExceptionTests
{
    [Fact]
    public void The_program_must_have_a_name()
    {
        Assert.Throws<ArgumentNullException>("program", () => new ProcessStartException(null!, "Cannot start."));
        Assert.Throws<ArgumentException>("program", () => new ProcessStartException("", "Cannot start."));
        Assert.Throws<ArgumentNullException>("program", () => new ProgramNotFoundException(null!));
        Assert.Throws<ArgumentException>("program", () => new ProgramNotFoundException(""));
    }

    [Fact]
    public void An_exception_keeps_the_program_the_message_and_the_cause()
    {
        var cause = new IOException("The disk is gone.");
        var exception = new ProcessStartException("git", "Cannot start.", cause);

        Assert.Equal(("git", "Cannot start."), (exception.Program, exception.Message));
        Assert.Same(cause, exception.InnerException);
        Assert.Null(new ProcessStartException("git", "Cannot start.").InnerException);
        Assert.Equal(" ", new ProcessStartException(" ", "Cannot start.").Program);
    }
}
