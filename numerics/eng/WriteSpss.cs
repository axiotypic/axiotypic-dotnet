#!/usr/bin/env -S dotnet --
#:project ../src/Axiotypic.DataFrames.Spss/Axiotypic.DataFrames.Spss.csproj
#:include ../test/Axiotypic.DataFrames.Spss.Tests/WrittenFile.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Spss;

// Writes the file that the tests compare with, and that pyreadstat reads. The time is fixed, so that each run gives the same
// file.
using var stream = new MemoryStream();
SpssFrames.Write(stream, WrittenFile.Create());
var bytes = stream.ToArray();
"29 Dec 2612:00:00"u8.CopyTo(bytes.AsSpan(WrittenFile.TimeOfWriting));
File.WriteAllBytes(args[0], bytes);
