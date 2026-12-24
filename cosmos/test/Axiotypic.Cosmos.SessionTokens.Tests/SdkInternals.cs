// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

internal static class SdkInternals
{
    /// <summary>
    /// The assembly that holds the SDK's own code for session tokens and header names.
    /// </summary>
    public static Assembly Direct { get; } = Assembly.Load(
        typeof(CosmosClient).Assembly.GetReferencedAssemblies()
            .Single(name => name.Name == "Microsoft.Azure.Cosmos.Direct"));
}
