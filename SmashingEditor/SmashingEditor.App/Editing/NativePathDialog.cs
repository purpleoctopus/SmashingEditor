using System.Diagnostics;
using System.Text;

namespace SmashingEditor.App;

internal enum NativeDialogResult
{
    Picked,
    Cancelled,
    Unavailable
}

internal readonly record struct NativeDialogPick(NativeDialogResult Result, string Path);

/// <summary>
/// Native OS file/folder dialogs via a child process so GTK is not linked into the SDL window.
/// Callers must not wait on the game thread — GNOME treats an unpumped SDL window as hung.
/// </summary>
internal static class NativePathDialog
{
    public static Task<NativeDialogPick> OpenFileAsync(string title, string? defaultDirectory, string filter) =>
        RunAsync(() => Pack(TryPick(title, defaultDirectory, filter, save: false, folder: false, out string path), path));

    public static Task<NativeDialogPick> SaveFileAsync(string title, string? defaultDirectory, string filter) =>
        RunAsync(() => Pack(TryPick(title, defaultDirectory, filter, save: true, folder: false, out string path), path));

    public static Task<NativeDialogPick> PickFolderAsync(string title, string? defaultDirectory) =>
        RunAsync(() => Pack(TryPick(title, defaultDirectory, filter: string.Empty, save: false, folder: true, out string path), path));

    private static Task<NativeDialogPick> RunAsync(Func<NativeDialogPick> pick) => Task.Run(pick);

    private static NativeDialogPick Pack(NativeDialogResult result, string path) => new(result, path);

    private static NativeDialogResult TryPick(
        string title,
        string? defaultDirectory,
        string filter,
        bool save,
        bool folder,
        out string path)
    {
        path = string.Empty;
        if (OperatingSystem.IsWindows())
        {
            return TryWindowsForms(title, defaultDirectory, filter, save, folder, out path);
        }

        NativeDialogResult zenity = TryZenity(title, defaultDirectory, filter, save, folder, out path);
        if (zenity != NativeDialogResult.Unavailable)
        {
            return zenity;
        }

        return TryKdialog(title, defaultDirectory, filter, save, folder, out path);
    }

    private static NativeDialogResult TryZenity(
        string title,
        string? defaultDirectory,
        string filter,
        bool save,
        bool folder,
        out string path)
    {
        path = string.Empty;
        if (!HasCommand("zenity"))
        {
            return NativeDialogResult.Unavailable;
        }

        var args = new List<string> { "--title", title };
        if (folder)
        {
            args.Add("--file-selection");
            args.Add("--directory");
        }
        else
        {
            args.Add("--file-selection");
            if (save)
            {
                args.Add("--save");
                args.Add("--confirm-overwrite");
            }
        }

        if (!string.IsNullOrEmpty(defaultDirectory))
        {
            string? existing = ExistingDirectory(defaultDirectory);
            if (existing is not null)
            {
                string prefix = existing.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                + Path.DirectorySeparatorChar;
                args.Add("--filename");
                args.Add(prefix);
            }
        }

        if (!folder && !string.IsNullOrEmpty(filter))
        {
            args.Add("--file-filter");
            args.Add(filter);
        }

        return TryRun("zenity", args, out path);
    }

    private static NativeDialogResult TryKdialog(
        string title,
        string? defaultDirectory,
        string filter,
        bool save,
        bool folder,
        out string path)
    {
        path = string.Empty;
        if (!HasCommand("kdialog"))
        {
            return NativeDialogResult.Unavailable;
        }

        string start = ExistingDirectory(defaultDirectory) ?? Environment.CurrentDirectory;

        var args = new List<string> { "--title", title };
        if (folder)
        {
            args.Add("--getexistingdirectory");
            args.Add(start);
        }
        else if (save)
        {
            args.Add("--getsavefilename");
            args.Add(start);
            if (!string.IsNullOrEmpty(filter))
            {
                args.Add(KdialogFilter(filter));
            }
        }
        else
        {
            args.Add("--getopenfilename");
            args.Add(start);
            if (!string.IsNullOrEmpty(filter))
            {
                args.Add(KdialogFilter(filter));
            }
        }

        return TryRun("kdialog", args, out path);
    }

    private static NativeDialogResult TryWindowsForms(
        string title,
        string? defaultDirectory,
        string filter,
        bool save,
        bool folder,
        out string path)
    {
        path = string.Empty;
        string script = folder
            ? WindowsFolderScript(title, defaultDirectory)
            : WindowsFileScript(title, defaultDirectory, filter, save);

        return TryRun(
            "powershell",
            ["-NoProfile", "-STA", "-Command", script],
            out path);
    }

    private static string WindowsFileScript(string title, string? defaultDirectory, string filter, bool save)
    {
        var script = new StringBuilder();
        script.Append("Add-Type -AssemblyName System.Windows.Forms; ");
        script.Append(save
            ? "$d = New-Object System.Windows.Forms.SaveFileDialog; "
            : "$d = New-Object System.Windows.Forms.OpenFileDialog; ");
        script.Append($"$d.Title = '{EscapePs(title)}'; ");
        script.Append("$d.CheckFileExists = $false; ");
        if (!string.IsNullOrEmpty(defaultDirectory))
        {
            string? existing = ExistingDirectory(defaultDirectory);
            if (existing is not null)
            {
                script.Append($"$d.InitialDirectory = '{EscapePs(existing)}'; ");
            }
        }

        if (!string.IsNullOrEmpty(filter))
        {
            script.Append($"$d.Filter = '{EscapePs(WindowsFilter(filter))}'; ");
        }

        script.Append("if ($d.ShowDialog() -eq 'OK') { [Console]::Out.Write($d.FileName) }");
        return script.ToString();
    }

    private static string WindowsFolderScript(string title, string? defaultDirectory)
    {
        var script = new StringBuilder();
        script.Append("Add-Type -AssemblyName System.Windows.Forms; ");
        script.Append("$d = New-Object System.Windows.Forms.FolderBrowserDialog; ");
        script.Append($"$d.Description = '{EscapePs(title)}'; ");
        if (!string.IsNullOrEmpty(defaultDirectory))
        {
            string? existing = ExistingDirectory(defaultDirectory);
            if (existing is not null)
            {
                script.Append($"$d.SelectedPath = '{EscapePs(existing)}'; ");
            }
        }

        script.Append("if ($d.ShowDialog() -eq 'OK') { [Console]::Out.Write($d.SelectedPath) }");
        return script.ToString();
    }

    private static string WindowsFilter(string zenityFilter)
    {
        // "World files | *.cs *.csproj" -> "World files|*.cs;*.csproj|All files|*.*"
        string[] parts = zenityFilter.Split('|', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
        {
            return "All files|*.*";
        }

        string patterns = string.Join(';', parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return $"{parts[0]}|{patterns}|All files|*.*";
    }

    private static string KdialogFilter(string zenityFilter)
    {
        string[] parts = zenityFilter.Split('|', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
        {
            return "*";
        }

        return $"{parts[1]}|{parts[0]}";
    }

    private static NativeDialogResult TryRun(string fileName, IReadOnlyList<string> args, out string path)
    {
        path = string.Empty;
        try
        {
            ProcessStartInfo start = new()
            {
                FileName = fileName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (string arg in args)
            {
                start.ArgumentList.Add(arg);
            }

            using Process process = Process.Start(start) ?? throw new IOException("failed to start dialog");
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            if (output.Length == 0)
            {
                return NativeDialogResult.Cancelled;
            }

            path = output;
            return NativeDialogResult.Picked;
        }
        catch (Exception exception) when (exception is IOException or System.ComponentModel.Win32Exception)
        {
            return NativeDialogResult.Unavailable;
        }
    }

    private static string? ExistingDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string current = Path.GetFullPath(path);
        while (!string.IsNullOrEmpty(current))
        {
            if (Directory.Exists(current))
            {
                return current;
            }

            string? parent = Path.GetDirectoryName(current);
            if (parent is null || string.Equals(parent, current, StringComparison.Ordinal))
            {
                return null;
            }

            current = parent;
        }

        return null;
    }

    private static bool HasCommand(string name)
    {
        try
        {
            using Process process = Process.Start(new ProcessStartInfo
            {
                FileName = "which",
                ArgumentList = { name },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }) ?? throw new IOException();
            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (Exception exception) when (exception is IOException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static string EscapePs(string value) => value.Replace("'", "''", StringComparison.Ordinal);
}
