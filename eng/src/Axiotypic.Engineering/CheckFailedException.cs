// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering;

/// <summary>A check that did not pass. The program prints its message and exits with 1.</summary>
internal class CheckFailedException(string message, Exception? innerException = null)
    : InvalidOperationException(message, innerException);

/// <summary>A package that the feed holds with different contents. Waiting cannot fix it.</summary>
internal sealed class PackageConflictException(string message) : CheckFailedException(message);
