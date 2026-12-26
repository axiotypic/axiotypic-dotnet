// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>How far a process on Linux has come since it got the signal to stop.</summary>
internal enum StopProgress
{
    /// <summary>Each of its threads has stopped or ended, so it starts nothing more.</summary>
    AtRest,

    /// <summary>
    /// A thread waits for something that the signal does not interrupt, such as a disk, or a child that has yet to load its
    /// program. If that child has stopped, the wait lasts until it is killed.
    /// </summary>
    Blocked,

    /// <summary>A thread stops once it gets a processor. On a busy machine, that can take a while.</summary>
    Running,
}
