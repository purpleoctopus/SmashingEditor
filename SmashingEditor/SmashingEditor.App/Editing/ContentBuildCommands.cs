using System.Diagnostics;
using System.Text;

namespace SmashingEditor.App;

internal sealed class ContentBuildResult
{
    public required int ExitCode { get; init; }

    public required string Output { get; init; }

    public required string Summary { get; init; }
}

/// <summary>
/// Runs MGCB as a child process. Never called from import. Uses <c>dotnet exec mgcb.dll</c>
/// because <c>dotnet mgcb</c> is broken on .NET 10.
/// </summary>
internal static class ContentBuildCommands
{
    public const string ToolVersion = "3.8.5.1";

    public static Task<ContentBuildResult> RunAsync(string contentProjectPath) =>
        Task.Run(() => Run(contentProjectPath));

    public static string? MissingToolMessage(string contentProjectPath)
    {
        string? dll = FindMgcbDll();
        bool manifest = FindToolManifest(contentProjectPath) is not null;
        if (dll is not null)
        {
            return null;
        }

        var builder = new StringBuilder("build content: MGCB was not found. Run `dotnet tool restore`");
        if (!manifest)
        {
            builder.Append(" from a folder that contains `.config/dotnet-tools.json`");
        }

        builder.Append(" (looked for dotnet-mgcb ");
        builder.Append(ToolVersion);
        builder.Append(" in the NuGet cache).");
        return builder.ToString();
    }

    private static ContentBuildResult Run(string contentProjectPath)
    {
        string full = Path.GetFullPath(contentProjectPath);
        if (!File.Exists(full))
        {
            return new ContentBuildResult
            {
                ExitCode = 1,
                Output = string.Empty,
                Summary = $"build content: file not found ({full})"
            };
        }

        string? missing = MissingToolMessage(full);
        if (missing is not null)
        {
            return new ContentBuildResult
            {
                ExitCode = 1,
                Output = string.Empty,
                Summary = missing
            };
        }

        string dll = FindMgcbDll()!;
        string working = Path.GetDirectoryName(full)!;
        EnsureDirectories(full, working);
        ProcessStartInfo start = new()
        {
            FileName = EffectCompiler.ResolveDotnet(),
            WorkingDirectory = working,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add(Path.GetFileName(full));
        EffectCompiler.ApplyWineEnvironment(start);

        try
        {
            if (!Monitor.TryEnter(EffectCompiler.MgcbGate, 25_000))
            {
                return new ContentBuildResult
                {
                    ExitCode = 1,
                    Output = string.Empty,
                    Summary = "build content: MGCB is busy compiling another shader"
                };
            }

            try
            {
                using Process process = Process.Start(start) ?? throw new IOException("failed to start MGCB");
                try
                {
                    process.StandardInput.Close();
                }
                catch (IOException)
                {
                }

                string stdout = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();
                process.WaitForExit();
                string output = (stdout + stderr).Trim();
                string summary = process.ExitCode == 0
                    ? SummarizeSuccess(output, Path.GetFileName(full))
                    : SummarizeFailure(output);
                return new ContentBuildResult
                {
                    ExitCode = process.ExitCode,
                    Output = output,
                    Summary = summary
                };
            }
            finally
            {
                Monitor.Exit(EffectCompiler.MgcbGate);
            }
        }
        catch (Exception exception) when (exception is IOException or System.ComponentModel.Win32Exception)
        {
            return new ContentBuildResult
            {
                ExitCode = 1,
                Output = exception.Message,
                Summary = $"build content: could not start MGCB ({exception.Message})"
            };
        }
    }

    private static string SummarizeSuccess(string output, string fileName)
    {
        if (output.Length == 0)
        {
            return $"built {fileName}";
        }

        return $"built {fileName}: {LastLine(output)}";
    }

    private static void EnsureDirectories(string contentProjectPath, string workingDirectory)
    {
        string platform = "DesktopGL";
        string output = "bin";
        string intermediate = "obj";
        foreach (string raw in File.ReadLines(contentProjectPath))
        {
            string line = raw.Trim();
            if (line.StartsWith("/platform:", StringComparison.Ordinal))
            {
                platform = line["/platform:".Length..].Trim();
            }
            else if (line.StartsWith("/outputDir:", StringComparison.Ordinal))
            {
                output = line["/outputDir:".Length..].Trim();
            }
            else if (line.StartsWith("/intermediateDir:", StringComparison.Ordinal))
            {
                intermediate = line["/intermediateDir:".Length..].Trim();
            }
        }

        output = output.Replace("$(Platform)", platform, StringComparison.OrdinalIgnoreCase);
        intermediate = intermediate.Replace("$(Platform)", platform, StringComparison.OrdinalIgnoreCase);
        Directory.CreateDirectory(Path.Combine(workingDirectory, output));
        Directory.CreateDirectory(Path.Combine(workingDirectory, intermediate));
    }

    private static string SummarizeFailure(string output)
    {
        if (output.Length == 0)
        {
            return "build content failed (no MGCB output)";
        }

        string[] lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string line in lines)
        {
            string trimmed = line.Trim();
            if (trimmed.Contains("Exception", StringComparison.Ordinal)
                || trimmed.StartsWith("error", StringComparison.OrdinalIgnoreCase))
            {
                return "build content failed: " + trimmed;
            }
        }

        return "build content failed: " + (lines.Length == 0 ? output : lines[^1]);
    }

    private static string LastLine(string output)
    {
        string[] lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? output : lines[^1];
    }

    internal static string? FindMgcbDll()
    {
        string? nuget = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (string.IsNullOrWhiteSpace(nuget))
        {
            nuget = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".nuget",
                "packages");
        }

        string dll = Path.Combine(nuget, "dotnet-mgcb", ToolVersion, "tools", "net8.0", "any", "mgcb.dll");
        return File.Exists(dll) ? dll : null;
    }

    internal static string? FindToolManifest(string startPath)
    {
        string? dir = Directory.Exists(startPath) ? startPath : Path.GetDirectoryName(startPath);
        while (!string.IsNullOrEmpty(dir))
        {
            string manifest = Path.Combine(dir, ".config", "dotnet-tools.json");
            if (File.Exists(manifest))
            {
                return manifest;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }
}
