using System.Diagnostics;
using System.Text.Json;

internal sealed class AppExclusions
{
    const string Codex = "OpenAI.Codex";
    readonly string file;
    static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    readonly HashSet<string> excluded = new(Names) { Codex };
    public IEnumerable<string> Items => excluded.OrderBy(Label, Names);
    public bool LoadFailed { get; private set; }

    public AppExclusions(string? path = null)
    {
        file = path != null ? Path.GetFullPath(path) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CallRecorder", "excluded-apps.json");
        if (!File.Exists(file)) return;
        try
        {
            var stored = JsonSerializer.Deserialize<string[]>(File.ReadAllText(file));
            if (stored == null || stored.Any(string.IsNullOrWhiteSpace)) throw new JsonException();
            excluded = new(stored, Names);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LoadFailed = true;
        }
    }

    public static string Identify(string? path, string processName)
    {
        if (path?.Contains(@"\WindowsApps\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) == true)
            return Codex;
        return string.IsNullOrEmpty(processName) ? "" : processName + ".exe";
    }

    public static string FromProcess(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            string name = process.ProcessName;
            string? path = null;
            try { path = process.MainModule?.FileName; }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            return Identify(path, name);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return ""; // An unidentified session still counts but cannot be excluded.
        }
    }

    public static string Label(string app) => app == "" ? "Неизвестное приложение" :
        Names.Equals(app, Codex) ? "Codex" : Path.GetFileNameWithoutExtension(app);

    public string[] Filter(IEnumerable<string> active) =>
        active.Where(app => !excluded.Contains(app)).Distinct(Names).OrderBy(Label, Names).ToArray();

    public void Set(string app, bool ignore)
    {
        if (string.IsNullOrWhiteSpace(app)) return;
        var copy = new HashSet<string>(excluded, Names);
        if (ignore) copy.Add(app); else copy.Remove(app);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string tmp = file + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(tmp, JsonSerializer.Serialize(copy));
        File.Move(tmp, file, true);
        if (ignore) excluded.Add(app); else excluded.Remove(app);
        LoadFailed = false;
    }
}
