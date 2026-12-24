// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Runs a program that was published for the browser in Node.js. The argument is the URL of the program's dotnet.js.
const { dotnet } = await import(process.argv[2]);

// Ends the program as an ordinary one ends, at once and with its exit code. Node.js alone would ignore the value that Main
// returns, and would wait for every timer that is still active. The empty writes come first, because process.exit() drops
// the output that a slow reader has not taken yet.
function end(exitCode) {
  process.stdout.write("", () => process.stderr.write("", () => process.exit(exitCode)));
}

// After an await, Environment.Exit only sets the exit code, and Node.js would turn 0 into 13.
process.on("beforeExit", () => {
  if (process.exitCode !== undefined) {
    end(process.exitCode);
  }
});

// After an await, a fault in WebAssembly itself comes here. Node.js alone would print the whole runtime before the error.
process.on("uncaughtException", (error) => {
  console.error(error);
  end(1);
});

try {
  end(await dotnet.runMain());
} catch (error) {
  // An exception in an async program comes here. Node.js alone would print its stack trace without its type and message.
  console.error(`${error.message}\n${error.stack}`);
  end(1);
}
