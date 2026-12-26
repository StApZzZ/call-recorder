using System.Diagnostics;
using System.Text.RegularExpressions;

internal static class Releases
{
    const string Repo = "https://github.com/StApZzZ/call-recorder";
    public static readonly Version Installed = new(typeof(Releases).Assembly.GetName().Version!.ToString(3));
    public static string Page(Version? v = null) => Repo + "/releases/" + (v == null ? "latest" : "tag/v" + v);
    public static Version Parse(string refs)
    {
        var stable = new List<Version>();
        foreach (string line in refs.Split('\n'))
        {
            var match = Regex.Match(line.Trim(), @"\srefs/tags/v([0-9]+\.[0-9]+\.[0-9]+)$");
            if (match.Success && Version.TryParse(match.Groups[1].Value, out var v)) stable.Add(v);
        }
        return stable.Max() ?? throw new FormatException();
    }
    public static async Task<Version> Latest()
    {
        string git = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe");
        var config = new ProcessStartInfo(git, "-c credential.helper= -c credential.helper=manager ls-remote --tags --refs " + Repo + ".git")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        config.Environment["GIT_TERMINAL_PROMPT"] = "0";
        config.Environment["GCM_INTERACTIVE"] = "Never";
        using var p = Process.Start(config)!;
        using var timeout = new CancellationTokenSource(45000);
        var output = p.StandardOutput.ReadToEndAsync();
        var errors = p.StandardError.ReadToEndAsync();
        try { await p.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { if (!p.HasExited) p.Kill(true); throw; }
        await errors;
        if (p.ExitCode != 0) throw new IOException();
        return Parse(await output);
    }
}
