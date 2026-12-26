using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

internal sealed class CallDetector
{
    long? firstSeen, lastSeen;
    bool handled;

    public bool Update(long now, bool active, bool recording)
    {
        if (lastSeen.HasValue && now - lastSeen.Value >= 12000)
        {
            firstSeen = lastSeen = null;
            handled = false;
        }
        if (!active)
        {
            if (!handled) firstSeen = null;
            return false;
        }
        firstSeen ??= now;
        lastSeen = now;
        if (recording) handled = true;
        if (handled || now - firstSeen.Value < 3000) return false;
        handled = true;
        return true;
    }

    public static bool IsOther(uint pid, int current) => pid != 0 && pid != current;

    public static string[] MicrophoneApps()
    {
        using var devices = new MMDeviceEnumerator();
        var apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool scanned = false;
        foreach (var endpoint in devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            using (endpoint)
                try
                {
                    var sessions = endpoint.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        using var session = sessions[i];
                        if (session.State == AudioSessionState.AudioSessionStateActive &&
                            IsOther(session.GetProcessID, Environment.ProcessId))
                            apps.Add(AppExclusions.FromProcess((int)session.GetProcessID));
                    }
                    scanned = true;
                }
                catch (System.Runtime.InteropServices.COMException) { }
        }
        if (!scanned) throw new InvalidOperationException("Микрофоны недоступны");
        return apps.ToArray();
    }
}

// Only count continuous successful observations during the current recording.
internal sealed class CallEndDetector
{
    long? activeSince, quietSince, previous;
    bool confirmed;
    public bool PromptVisible { get; private set; }

    public void Reset()
    {
        activeSince = quietSince = previous = null;
        confirmed = PromptVisible = false;
    }

    public bool Update(long now, bool active)
    {
        if (previous.HasValue && now - previous.Value > 2500)
            activeSince = quietSince = null;
        previous = now;
        if (active)
        {
            quietSince = null;
            PromptVisible = false;
            activeSince ??= now;
            if (now - activeSince.Value >= 3000) confirmed = true;
            return false;
        }
        activeSince = null;
        if (!confirmed) return false;
        quietSince ??= now;
        if (now - quietSince.Value < 20000) return false;
        confirmed = false;
        PromptVisible = true;
        return true;
    }
}
