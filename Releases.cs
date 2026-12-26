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
    public static async Task<Version> Latest() => Parse(await Git("ls-remote", "--tags", "--refs", Repo + ".git"));
    public static Task Download(string destination) => Git("clone", "--depth=1", "--single-branch", "--no-tags", "--branch", "windows-updates", Repo + ".git", destination);
    static async Task<string> Git(params string[] args)
    {
        string git = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe");
        var config = new ProcessStartInfo(git)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in new[] { "-c", "credential.helper=", "-c", "credential.helper=manager", "-c", "core.hooksPath=NUL" }.Concat(args))
            config.ArgumentList.Add(arg);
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
        return await output;
    }
}
