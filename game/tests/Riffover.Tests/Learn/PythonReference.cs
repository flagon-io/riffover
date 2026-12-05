using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Riffover.Tests.Learn;

/// <summary>
/// Finds and runs the Python learn pass (tools/learn/learn.py), the reference implementation.
/// Python is looked up via RIFFOVER_PYTHON (or the old OVERDUB_PYTHON), then tools/learn/.venv under the repo root, then
/// "python" on PATH. If it (or librosa) is missing, comparison tests pass with a note, unless
/// RIFFOVER_REQUIRE_PYTHON_REFERENCE=1, which CI sets so the comparison can't silently vanish.
/// </summary>
public static class PythonReference
{
    public static bool Required => Env("REQUIRE_PYTHON_REFERENCE") == "1";

    /// <summary>RIFFOVER_{name}, falling back to the pre-rename OVERDUB_{name}.</summary>
    private static string? Env(string name)
    {
        var value = Environment.GetEnvironmentVariable("RIFFOVER_" + name);
        return string.IsNullOrWhiteSpace(value) ? Environment.GetEnvironmentVariable("OVERDUB_" + name) : value;
    }

    public static string RepoRoot { get; } = FindRepoRoot();

    public static string LearnDir => Path.Combine(RepoRoot, "tools", "learn");

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "tools", "learn", "learn.py")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Couldn't find the repo root (tools/learn/learn.py) above " + AppContext.BaseDirectory);
    }

    public static IEnumerable<string> Candidates()
    {
        var env = Env("PYTHON");
        if (!string.IsNullOrWhiteSpace(env))
        {
            yield return env;
        }

        var venv = Path.Combine(LearnDir, ".venv");
        foreach (var p in new[] { Path.Combine(venv, "Scripts", "python.exe"), Path.Combine(venv, "bin", "python") })
        {
            if (File.Exists(p))
            {
                yield return p;
            }
        }

        yield return "python";
        yield return "python3";
    }

    /// <summary>A python that can import librosa, or null with the reason.</summary>
    public static (string? Python, string Why) Find()
    {
        var reasons = new List<string>();
        foreach (var candidate in Candidates())
        {
            try
            {
                var (code, stdout, stderr) = Run(candidate, new[] { "-c", "import librosa, soundfile; print(librosa.__version__)" }, TimeSpan.FromMinutes(3));
                if (code == 0)
                {
                    return (candidate, $"{candidate} (librosa {stdout.Trim()})");
                }

                reasons.Add($"{candidate}: exit {code}: {Last(stderr)}");
            }
            catch (Exception e)
            {
                reasons.Add($"{candidate}: {e.Message}");
            }
        }

        return (null, string.Join("; ", reasons));
    }

    public sealed record Job(string In, string Out, string Title, string Artist, double Duration, double Offset);

    /// <summary>Runs learn.main() for every job in one Python process (librosa imports once).</summary>
    public static void RunLearn(string python, IReadOnlyList<Job> jobs, string workDir)
    {
        var jobsPath = Path.Combine(workDir, "jobs.json");
        File.WriteAllText(jobsPath, JsonSerializer.Serialize(jobs.Select(j => new
        {
            @in = j.In,
            @out = j.Out,
            title = j.Title,
            artist = j.Artist,
            duration = j.Duration,
            offset = j.Offset,
        })));

        // Calls learn.main() exactly as the game's command line would, once per file.
        const string driver = """
            import json, sys
            sys.path.insert(0, sys.argv[1])
            import learn
            jobs = json.load(open(sys.argv[2], encoding="utf-8"))
            for j in jobs:
                code = learn.main(["--in", j["in"], "--out", j["out"], "--title", j["title"], "--artist", j["artist"],
                                   "--duration", repr(j["duration"]), "--start-offset", repr(j["offset"])])
                if code != 0:
                    sys.exit(code)
            """;
        var (exit, stdout, stderr) = Run(python, new[] { "-c", driver, LearnDir, jobsPath }, TimeSpan.FromMinutes(15));
        if (exit != 0)
        {
            throw new InvalidOperationException($"learn.py failed (exit {exit}):\n{stdout}\n{stderr}");
        }
    }

    private static string Last(string s)
    {
        var lines = s.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length > 0 ? lines[^1].Trim() : "";
    }

    public static (int Code, string Stdout, string Stderr) Run(string exe, IEnumerable<string> args, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Couldn't start " + exe);
        var so = p.StandardOutput.ReadToEndAsync();
        var se = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeout))
        {
            try
            {
                p.Kill(entireProcessTree: true);
            }
            catch
            {
                // already gone
            }

            throw new TimeoutException($"{exe} timed out after {timeout}.");
        }

        return (p.ExitCode, so.Result, se.Result);
    }
}
