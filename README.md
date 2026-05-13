# DotNetSolutionsMerger

Production-oriented `.sln` / `.slnx` / project merger that writes a single `.slnx` by default.

Usage:

```csharp
await SolutionMerger.MergeDirectoryAsync(
    inputDirectory: @"C:\repo",
    outputSolutionPath: @"C:\repo\Merged.slnx",
    options: new SolutionMergeOptions { Log = Console.WriteLine },
    cancellationToken: cancellationToken);
```

Requires .NET 10 SDK and Microsoft.VisualStudio.SolutionPersistence 1.0.52.
