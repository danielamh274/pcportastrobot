using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AstroHybrid.App.Services
{
    // Reads PS5 fake packages and .ffpfsc/.ffpfs/.ffpkg/.exfat images through tools\ps5pkgx.exe, the package reader built with the runtime
    // (far-ps5pkg's GPL-2.0 core). Setup extracts only the startup files; the game streams everything else
    // from the package itself, which is never copied or changed.
    public static class PackageReader
    {
        public const string ToolName = "ps5pkgx.exe";

        public sealed class Entry
        {
            public Entry(string path, bool isDirectory, long size)
            {
                Path = path;
                IsDirectory = isDirectory;
                Size = size;
            }

            public string Path { get; }
            public bool IsDirectory { get; }
            public long Size { get; }
        }

        public sealed class Listing
        {
            public string Kind { get; set; } = "";
            public string ContentId { get; set; } = "";
            public List<string> Notes { get; } = new List<string>();
            public Dictionary<string, Entry> Entries { get; } = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

            // True when the package's game files could be read (and not only its outer metadata).
            public bool HasGameFiles => Entries.ContainsKey("eboot.bin");
        }

        // tools\ps5pkgx.exe in the release folder (the one holding Run-AstroHybrid.bat), or next to the app.
        public static string ToolPath(string? rootDirectory = null)
        {
            if (rootDirectory != null) return System.IO.Path.Combine(rootDirectory, "tools", ToolName);
            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            for (var dir = new DirectoryInfo(exeDir); dir != null; dir = dir.Parent)
            {
                if (File.Exists(System.IO.Path.Combine(dir.FullName, "Run-AstroHybrid.bat")))
                    return System.IO.Path.Combine(dir.FullName, "tools", ToolName);
            }
            return System.IO.Path.Combine(exeDir, "tools", ToolName);
        }

        public static Listing List(string packagePath, string? toolPath = null, CancellationToken cancellationToken = default)
        {
            var listing = new Listing();
            Run(toolPath, new[] { "l", packagePath }, line =>
            {
                if (line.StartsWith("# kind ", StringComparison.Ordinal)) listing.Kind = line.Substring(7);
                else if (line.StartsWith("# content_id ", StringComparison.Ordinal)) listing.ContentId = line.Substring(13);
                else if (line.StartsWith("# note ", StringComparison.Ordinal)) listing.Notes.Add(line.Substring(7));
                else if (line.Length > 4 && (line[0] == 'D' || line[0] == 'F') && line[1] == ' ')
                {
                    int space = line.IndexOf(' ', 2);
                    if (space < 0 || !long.TryParse(line.Substring(2, space - 2), out var size)) return;
                    var path = line.Substring(space + 1).Replace('\\', '/');
                    listing.Entries[path] = new Entry(path, line[0] == 'D', size);
                }
            }, cancellationToken);
            return listing;
        }

        // Extracts the given files and directories (recursively) into outputDirectory, keeping their paths.
        public static void Extract(string packagePath, string outputDirectory, IEnumerable<string> paths,
            IProgress<ArchiveProgress>? progress, string? toolPath = null, CancellationToken cancellationToken = default)
        {
            var args = new List<string> { "x", packagePath, outputDirectory };
            args.AddRange(paths);
            Run(toolPath, args, line =>
            {
                if (progress == null || !line.StartsWith("#progress ", StringComparison.Ordinal)) return;
                var parts = line.Split(' ');
                if (parts.Length != 3 || !long.TryParse(parts[1], out var done) || !long.TryParse(parts[2], out var total)) return;
                var percent = total == 0 ? 100 : (int)Math.Min(100, done * 100 / total);
                progress.Report(new ArchiveProgress(percent, "Extracting setup files from the package", done, total));
            }, cancellationToken);
        }

        private static void Run(string? toolPath, IEnumerable<string> args, Action<string> onLine, CancellationToken cancellationToken)
        {
            var tool = toolPath ?? ToolPath();
            if (!File.Exists(tool))
                throw new FileNotFoundException($"The package reader {ToolName} is missing from the tools folder. Extract the whole download again.", tool);
            var psi = new ProcessStartInfo(tool, string.Join(" ", args.Select(Quote)))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using var process = Process.Start(psi) ?? throw new InvalidOperationException($"{ToolName} could not be started.");
            var errors = new StringBuilder();
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (errors) errors.AppendLine(e.Data); };
            process.BeginErrorReadLine();
            using (cancellationToken.Register(() => { try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } }))
            {
                string? line;
                while ((line = process.StandardOutput.ReadLine()) != null) onLine(line);
                process.WaitForExit();
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                string message;
                lock (errors) message = errors.ToString().Trim();
                if (message.StartsWith("error: ", StringComparison.Ordinal)) message = message.Substring(7);
                throw new InvalidDataException(string.IsNullOrEmpty(message) ? $"{ToolName} failed with exit code {process.ExitCode}." : message);
            }
        }

        // Windows command-line quoting (CommandLineToArgvW rules).
        private static string Quote(string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
            var sb = new StringBuilder("\"");
            int backslashes = 0;
            foreach (var c in arg)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '"') sb.Append('\\', backslashes * 2 + 1);
                else sb.Append('\\', backslashes);
                backslashes = 0;
                sb.Append(c);
            }
            sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }
    }
}
