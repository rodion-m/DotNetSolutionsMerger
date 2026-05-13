using DotNetSolutionsMerger;
using System.CommandLine;

internal static class Program
{
    private static readonly HashSet<string> SupportedFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sln", ".slnx", ".csproj", ".vbproj", ".fsproj", ".vcxproj", ".shproj",
        ".sqlproj", ".dbproj", ".wixproj", ".wapproj", ".esproj", ".njsproj", ".proj"
    };

    public static Task<int> Main(string[] args)
    {
        RootCommand rootCommand = BuildRootCommand();
        return rootCommand.Parse(args).InvokeAsync();
    }

    private static RootCommand BuildRootCommand()
    {
        Option<string[]> inputOption = new("--input", "-i")
        {
            Description = "Input .sln/.slnx/project files, or directories to scan recursively.",
            Required = true,
            AllowMultipleArgumentsPerToken = true
        };

        Option<string> outputOption = new("--output", "-o")
        {
            Description = "Output solution path. Use .slnx for the .NET 10-friendly XML format, .sln for legacy format, or omit the extension to default to .slnx.",
            Required = true
        };

        Option<MissingProjectPolicy> missingProjectPolicyOption = new("--missing-projects")
        {
            Description = "How to handle projects referenced by input solutions but missing on disk.",
            DefaultValueFactory = _ => MissingProjectPolicy.SkipWithWarning
        };

        Option<DuplicateProjectPolicy> duplicateProjectPolicyOption = new("--duplicates")
        {
            Description = "How to handle the same project appearing in multiple input solutions.",
            DefaultValueFactory = _ => DuplicateProjectPolicy.MergeMetadata
        };

        Option<bool> noStandaloneProjectsOption = new("--no-standalone-projects")
        {
            Description = "When an input is a directory, do not add project files that are not already referenced by discovered solutions."
        };

        Option<bool> noSourceFoldersOption = new("--no-source-folders")
        {
            Description = "Do not group projects under top-level folders named after their source solutions."
        };

        Option<bool> flatStandaloneProjectsOption = new("--flat-standalone-projects")
        {
            Description = "Do not group standalone projects by directory under the 'Standalone Projects' solution folder."
        };

        Option<bool> noRoundTripValidationOption = new("--no-roundtrip-validation")
        {
            Description = "Skip reopening the generated solution to validate serializer round-tripping."
        };

        Option<bool> verboseOption = new("--verbose", "-v")
        {
            Description = "Write progress information to stderr."
        };

        inputOption.Validators.Add(result =>
        {
            string[] inputs = result.GetValue(inputOption) ?? [];
            if (inputs.Length == 0)
            {
                result.AddError("At least one input path is required.");
                return;
            }

            foreach (string input in inputs)
            {
                if (string.IsNullOrWhiteSpace(input))
                {
                    result.AddError("Input paths cannot be empty.");
                    continue;
                }

                if (!Directory.Exists(input) && !File.Exists(input))
                {
                    result.AddError($"Input path does not exist: {input}");
                    continue;
                }

                if (File.Exists(input) && !SupportedFileExtensions.Contains(Path.GetExtension(input)))
                {
                    result.AddError($"Unsupported input file extension: {input}");
                }
            }
        });

        outputOption.Validators.Add(result =>
        {
            string? output = result.GetValue(outputOption);
            if (string.IsNullOrWhiteSpace(output))
            {
                result.AddError("Output path is required.");
                return;
            }

            string extension = Path.GetExtension(output);
            if (!string.IsNullOrEmpty(extension) &&
                !extension.Equals(".sln", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase))
            {
                result.AddError("Output path must end with .sln, .slnx, or have no extension to default to .slnx.");
            }
        });

        RootCommand rootCommand = new("Merge multiple .NET solutions/projects into one .slnx or .sln file.");
        rootCommand.Options.Add(inputOption);
        rootCommand.Options.Add(outputOption);
        rootCommand.Options.Add(missingProjectPolicyOption);
        rootCommand.Options.Add(duplicateProjectPolicyOption);
        rootCommand.Options.Add(noStandaloneProjectsOption);
        rootCommand.Options.Add(noSourceFoldersOption);
        rootCommand.Options.Add(flatStandaloneProjectsOption);
        rootCommand.Options.Add(noRoundTripValidationOption);
        rootCommand.Options.Add(verboseOption);

        rootCommand.SetAction(async (parseResult, cancellationToken) =>
        {
            string[] inputs = parseResult.GetValue(inputOption) ?? [];
            string output = parseResult.GetValue(outputOption)
                ?? throw new InvalidOperationException("Output path was not parsed.");
            bool verbose = parseResult.GetValue(verboseOption);

            SolutionMergeOptions options = new()
            {
                MissingProjectPolicy = parseResult.GetValue(missingProjectPolicyOption),
                DuplicateProjectPolicy = parseResult.GetValue(duplicateProjectPolicyOption),
                IncludeStandaloneProjectsWhenExpandingDirectories = !parseResult.GetValue(noStandaloneProjectsOption),
                GroupProjectsBySourceSolution = !parseResult.GetValue(noSourceFoldersOption),
                GroupStandaloneProjectsByDirectory = !parseResult.GetValue(flatStandaloneProjectsOption),
                ValidateRoundTrip = !parseResult.GetValue(noRoundTripValidationOption),
                Log = verbose ? message => Console.Error.WriteLine($"[merge] {message}") : null
            };

            try
            {
                SolutionMergeResult result = await SolutionMerger.MergeAsync(
                    inputs,
                    output,
                    options,
                    cancellationToken).ConfigureAwait(false);

                Console.WriteLine($"Merged {result.SourceSolutionCount} source solution(s).");
                Console.WriteLine($"Added {result.AddedProjectCount} project(s); skipped {result.SkippedProjects.Count} project/reference(s).");
                Console.WriteLine($"Output: {result.OutputPath}");

                foreach (string warning in result.Warnings)
                {
                    Console.Error.WriteLine($"warning: {warning}");
                }

                return 0;
            }
            catch (OperationCanceledException)
            {
                Console.Error.WriteLine("Merge canceled.");
                return 130;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"error: {ex.Message}");
                if (verbose && ex.StackTrace is not null)
                {
                    Console.Error.WriteLine(ex.StackTrace);
                }

                return 1;
            }
        });

        return rootCommand;
    }
}
