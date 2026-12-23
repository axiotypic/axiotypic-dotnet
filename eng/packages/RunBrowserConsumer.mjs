// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Runs a program that was published for the browser in Node.js. The argument is the URL of the program's dotnet.js.
const { dotnet } = await import(process.argv[2]);
try {
  // Node.js does not use the exit code that Main returns. If this script ignored it, a program that returns 3 would pass.
  process.exitCode = await dotnet.run();
} catch (error) {
  // An exception in an async program comes here. Node.js alone would print its stack trace without its type and message.
  console.error(`${error.message}\n${error.stack}`);
  process.exitCode = 1;
}
