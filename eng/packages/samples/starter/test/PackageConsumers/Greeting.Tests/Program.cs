// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using Axiotypic.Starter;

if (Greeting.For("Ada") != "Hello, Ada.")
{
    throw new InvalidOperationException("The greeting changed.");
}
