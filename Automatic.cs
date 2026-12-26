using System.Text.Json;

internal sealed class AutoRules
{
    readonly string file;
    readonly Dictionary<string, int> modes = new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> Items => modes.Keys;
    public int? Mode(string id) => modes.TryGetValue(id, out var mode) ? mode : null;
    public bool LoadFailed { get; private set; }

    public AutoRules(string? path = null)
    {
        file = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CallRecorder", "automatic.json");
        if (!File.Exists(file)) return;
        try
        {
            var stored = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(file));
            if (stored == null || stored.Any(p => string.IsNullOrWhiteSpace(p.Key) || p.Value is not (0 or 1))) throw new JsonException();
            modes = new(stored, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { LoadFailed = true; }
    }

    public void Set(string id, int? mode)
    {
        if (string.IsNullOrWhiteSpace(id) || mode is not (null or 0 or 1)) throw new ArgumentException();
        var copy = new Dictionary<string, int>(modes, StringComparer.OrdinalIgnoreCase);
        if (mode == null) copy.Remove(id); else copy[id] = mode.Value;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, JsonSerializer.Serialize(copy));
        File.Move(temp, file, true);
        if (mode == null) modes.Remove(id); else modes[id] = mode.Value;
        LoadFailed = false;
    }
}

internal sealed class AutoSession
{
    readonly Dictionary<string, long> since = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, long> blocked = new(StringComparer.OrdinalIgnoreCase);
    long? quiet, previous;
    public string? Owner { get; private set; }
    public void Started(string app) { Owner = app; quiet = null; }
    public void Stopped(long now)
    {
        if (Owner != null) blocked[Owner] = now;
        Owner = null;
        quiet = null;
        since.Clear();
    }
    // A manually stopped call may only restart after a continuous inactive interval.
    public (string? Start, bool Stop) Update(long now, IEnumerable<string> selected, bool recording)
    {
        var active = selected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (previous.HasValue && now - previous.Value > 2500)
        {
            since.Clear();
            quiet = null;
            foreach (var id in blocked.Keys.ToArray()) blocked[id] = now;
        }
        previous = now;
        foreach (var id in blocked.Keys.ToArray())
        {
            if (active.Contains(id)) blocked[id] = now;
            else if (now - blocked[id] >= 12000) blocked.Remove(id);
        }
        foreach (var id in since.Keys.Where(id => !active.Contains(id)).ToArray()) since.Remove(id);
        if (Owner != null)
        {
            if (active.Contains(Owner)) quiet = null; else quiet ??= now;
            return (null, quiet.HasValue && now - quiet.Value >= 20000);
        }
        if (recording)
        {
            foreach (var id in active) blocked[id] = now;
            return default;
        }
        foreach (var id in active.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
        {
            if (blocked.ContainsKey(id)) continue;
            since.TryAdd(id, now);
            if (now - since[id] >= 3000)
            {
                blocked[id] = now;
                return (id, false);
            }
        }
        return default;
    }
}
