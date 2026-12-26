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

    public static bool OtherMicActive()
    {
        using var devices = new MMDeviceEnumerator();
        bool found = false, scanned = false;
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
                            IsOther(session.GetProcessID, Environment.ProcessId)) found = true;
                    }
                    scanned = true;
                }
                catch (System.Runtime.InteropServices.COMException) { }
        }
        if (!scanned) throw new InvalidOperationException("Микрофоны недоступны");
        return found;
    }
}
