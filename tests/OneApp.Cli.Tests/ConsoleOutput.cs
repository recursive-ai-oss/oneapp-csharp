namespace OneApp.Cli.Tests;

// Tests in this collection swap the process-wide Console.Out to read what the tool prints. A collection that disables parallelization runs after every
// parallel one has finished and one class at a time, so no other test's console output lands in the swapped writer and none of these loses its own.
[CollectionDefinition("Console output", DisableParallelization = true)]
public sealed class ConsoleOutput;
