using System.Diagnostics;
using System.Threading.Tasks;
using SmashingEditor.Assets;
using SmashingEditor.WorldCode;

namespace SmashingEditor.App;

/// <summary>
/// Compiles a world <c>.fx</c> to a sibling <c>.mgfxo</c> with MGCB EffectProcessor
/// (Wine on Linux, same prefix as <c>scripts/compile-editor-effects.sh</c>) and
/// registers it in the attached content project when the file lives under that folder.
/// </summary>
internal static class EffectCompiler
{
    internal static readonly object MgcbGate = new();

    private const int TimeoutMs = 25_000;

    private const int KillWaitMs = 5_000;

    public static bool TryEnsureCompiled(
        string fxPath,
        ProjectProfile? profile,
        out string mgfxoPath,
        out string message)
    {
        mgfxoPath = CompiledEffectFile.MgfxoPath(fxPath);
        message = string.Empty;
        if (!File.Exists(fxPath))
        {
            message = "effect: .fx file is missing";
            return false;
        }

        bool compiled = false;
        if (!CompiledEffectFile.IsCurrent(fxPath, mgfxoPath))
        {
            if (!TryCompile(fxPath, mgfxoPath, out message))
            {
                return false;
            }

            compiled = true;
        }

        string register = TryRegister(fxPath, profile);
        if (compiled && register.Length > 0)
        {
            message = message.Length == 0 ? register : message + "; " + register;
        }
        else if (compiled && message.Length == 0)
        {
            message = "compiled " + Path.GetFileName(mgfxoPath);
        }
        else if (!compiled && register.StartsWith("registered ", StringComparison.Ordinal))
        {
            message = register;
        }

        return true;
    }

    internal static string TryRegister(string fxPath, ProjectProfile? profile)
    {
        string? mgcbPath = profile?.ResolvedContentProject;
        if (string.IsNullOrEmpty(mgcbPath) || !File.Exists(mgcbPath))
        {
            return string.Empty;
        }

        ContentProjectDocument? document = ContentProjectFile.TryLoad(mgcbPath, out _);
        if (document is not { Writable: true })
        {
            return string.Empty;
        }

        string begin = ContentProjectFile.BeginPathFor(document.Path, fxPath);
        if (begin.StartsWith("..", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        if (ContentProjectFile.Contains(document, begin))
        {
            return string.Empty;
        }

        if (!PipelineDefaults.TryGet(".fx", out string importer, out string processor))
        {
            return string.Empty;
        }

        try
        {
            return ContentProjectFile.Append(
                document,
                begin,
                importer,
                processor,
                parameters: null,
                AtomicTextFile.WriteBytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "content project: " + exception.Message;
        }
    }

    private static bool TryCompile(string fxPath, string mgfxoPath, out string message)
    {
        string? dll = ContentBuildCommands.FindMgcbDll();
        if (dll is null)
        {
            message = "effect: MGCB was not found; run `dotnet tool restore` then assign the effect again";
            return false;
        }

        if (!Monitor.TryEnter(MgcbGate, TimeoutMs))
        {
            message = "effect: MGCB is busy compiling another shader";
            return false;
        }

        string temp = Path.Combine(Path.GetTempPath(), "smashing-fx-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            string name = Path.GetFileName(fxPath);
            File.Copy(fxPath, Path.Combine(temp, name), overwrite: true);
            string mgcb = Path.Combine(temp, "effect.mgcb");
            File.WriteAllText(
                mgcb,
                $"""
                /outputDir:bin
                /intermediateDir:obj
                /platform:DesktopGL
                /config:
                /profile:Reach
                /compress:False

                #begin {name}
                /importer:EffectImporter
                /processor:EffectProcessor
                /build:{name}

                """);

            ProcessStartInfo start = new()
            {
                FileName = ResolveDotnet(),
                WorkingDirectory = temp,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            start.ArgumentList.Add("exec");
            start.ArgumentList.Add(dll);
            start.ArgumentList.Add("/@:" + mgcb);
            ApplyWineEnvironment(start);
            return RunMgcb(start, temp, name, mgfxoPath, out message);
        }
        catch (Exception exception) when (exception is IOException
                                                         or UnauthorizedAccessException
                                                         or System.ComponentModel.Win32Exception)
        {
            message = "effect: could not compile .fx (" + exception.Message + ")";
            return false;
        }
        finally
        {
            Monitor.Exit(MgcbGate);
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static bool RunMgcb(
        ProcessStartInfo start,
        string temp,
        string name,
        string mgfxoPath,
        out string message)
    {
        using Process process = Process.Start(start)
                                ?? throw new IOException("failed to start MGCB");
        try
        {
            process.StandardInput.Close();
        }
        catch (IOException)
        {
        }

        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeoutMs))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            process.WaitForExit(KillWaitMs);
            message = "effect: MGCB timed out compiling " + name + " (Wine did not finish)";
            return false;
        }

        Task.WaitAll([stdout, stderr], KillWaitMs);
        string output = string.Empty;
        if (stdout.IsCompletedSuccessfully)
        {
            output += stdout.Result;
        }

        if (stderr.IsCompletedSuccessfully)
        {
            output += stderr.Result;
        }

        output = output.Trim();
        if (process.ExitCode != 0)
        {
            message = SummarizeCompileFailure(output, name);
            return false;
        }

        string xnb = Path.Combine(temp, "bin", Path.GetFileNameWithoutExtension(name) + ".xnb");
        if (!File.Exists(xnb))
        {
            message = "effect: MGCB produced no .xnb for " + name;
            return false;
        }

        if (!CompiledEffectFile.TryExtractFromXnb(File.ReadAllBytes(xnb), out byte[] mgfxo))
        {
            message = "effect: compiled .xnb did not contain MGFX bytes";
            return false;
        }

        AtomicTextFile.WriteBytes(mgfxoPath, mgfxo);
        message = "compiled " + Path.GetFileName(mgfxoPath);
        return true;
    }

    internal static string ResolveDotnet()
    {
        string? host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (!string.IsNullOrWhiteSpace(host) && File.Exists(host))
        {
            return host;
        }

        string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (string directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(directory, "dotnet");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return "dotnet";
    }

    internal static void ApplyWineEnvironment(ProcessStartInfo start)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? wine = Environment.GetEnvironmentVariable("MGFXC_WINE_PATH");
        if (string.IsNullOrWhiteSpace(wine))
        {
            wine = Path.Combine(home, ".winemonogame");
        }

        string? dotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        string? nuget = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        string path = "/usr/local/bin"
                      + Path.PathSeparator
                      + "/usr/bin"
                      + Path.PathSeparator
                      + "/bin";
        string homeDotnet = Path.Combine(home, ".dotnet");
        if (Directory.Exists(homeDotnet))
        {
            path = homeDotnet + Path.PathSeparator + path;
        }

        if (!string.IsNullOrWhiteSpace(dotnetRoot) && Directory.Exists(dotnetRoot))
        {
            path = dotnetRoot + Path.PathSeparator + path;
        }

        List<string> keys = [.. start.Environment.Keys];
        for (int i = 0; i < keys.Count; i++)
        {
            start.Environment.Remove(keys[i]);
        }

        start.Environment["HOME"] = home;
        start.Environment["USER"] = Environment.UserName;
        start.Environment["LOGNAME"] = Environment.UserName;
        start.Environment["PATH"] = path;
        start.Environment["LANG"] = "C.UTF-8";
        start.Environment["LC_ALL"] = "C.UTF-8";
        start.Environment["TMPDIR"] = Path.GetTempPath();
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["MGFXC_WINE_PATH"] = wine;
        start.Environment["WINEPREFIX"] = wine;
        start.Environment["WINEARCH"] = "win64";
        start.Environment["WINEDLLOVERRIDES"] = "d3dcompiler_47=n,explorer.exe=e,services.exe=f";
        start.Environment["WINEDEBUG"] = "-all";
        start.Environment["WINEESYNC"] = "0";
        start.Environment["WINEFSYNC"] = "0";
        if (!string.IsNullOrWhiteSpace(dotnetRoot))
        {
            start.Environment["DOTNET_ROOT"] = dotnetRoot;
        }

        if (!string.IsNullOrWhiteSpace(nuget))
        {
            start.Environment["NUGET_PACKAGES"] = nuget;
        }
    }

    private static string SummarizeCompileFailure(string output, string name)
    {
        if (output.Length == 0)
        {
            return "effect: MGCB failed to compile " + name;
        }

        string[] lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string line in lines)
        {
            string trimmed = line.Trim();
            if (trimmed.Contains("Exception", StringComparison.Ordinal)
                || trimmed.Contains("error", StringComparison.OrdinalIgnoreCase)
                || trimmed.Contains("failed", StringComparison.OrdinalIgnoreCase))
            {
                return "effect: " + trimmed;
            }
        }

        return "effect: " + lines[^1];
    }
}
