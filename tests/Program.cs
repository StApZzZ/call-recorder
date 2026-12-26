using System.Diagnostics;
using NAudio.CoreAudioApi;

void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("OK " + name);
}
var d = new CallDetector();
Check(!CallDetector.IsOther(0, 42) && !CallDetector.IsOther(42, 42) && CallDetector.IsOther(13, 42), "ignore self and system");
Check(!d.Update(0, true, false) && !d.Update(1000, false, false) && !d.Update(3000, true, false), "brief activation");
Check(d.Update(6000, true, false) && !d.Update(7000, true, false), "single reminder");
Check(!d.Update(8000, false, false) && !d.Update(10000, true, false), "brief mute");
Check(!d.Update(23000, true, false) && d.Update(26000, true, false), "next call");
Check(!d.Update(40000, true, true) && !d.Update(44000, true, false), "recording suppression");
Console.WriteLine("Windows microphone session count: " + CallDetector.MicrophoneApps().Length);
var settings = Directory.CreateTempSubdirectory("ExclusionTests-");
try
{
    string path = Path.Combine(settings.FullName, "apps.json");
    var rules = new AppExclusions(path);
    var codex = AppExclusions.Identify(@"C:\Program Files\WindowsApps\OpenAI.Codex_26.1_x64__example\app\ChatGPT.exe", "ChatGPT");
    var updated = AppExclusions.Identify(@"D:\WindowsApps\OpenAI.Codex_27.0_x64__example\app\resources\codex.exe", "codex");
    Check(rules.Filter([codex, updated]).Length == 0, "Codex excluded across versions");
    Check(rules.Filter([codex, "Zoom.exe", "zoom.exe"]).SequenceEqual(["Zoom.exe"]), "other call still active");
    Check(rules.Filter([AppExclusions.Identify(@"C:\Apps\ChatGPT.exe", "ChatGPT")]).Length == 1, "standalone ChatGPT unaffected");
    rules.Set("Zoom.exe", true);
    Check(new AppExclusions(path).Filter(["zoom.exe", codex, ""]).SequenceEqual([""]), "persistent exclusions and unknown session");
    rules.Set(codex, false);
    rules.Set("zoom.exe", false);
    Check(new AppExclusions(path).Filter([codex, "Zoom.exe"]).Length == 2, "restore even after restart");
    var call = new CallDetector();
    bool Tick(long time, params string[] apps) => call.Update(time, rules.Filter(apps).Length > 0, false);
    rules.Set(codex, true);
    Check(!Tick(0, codex) && !Tick(4000, codex) && !Tick(5000, codex, "Zoom.exe") && Tick(8000, codex, "Zoom.exe"), "only a real call triggers the reminder");
    var finish = new CallEndDetector();
    bool End(long time, params string[] apps) => finish.Update(time, rules.Filter(apps).Length > 0);
    for (int i = 0; i < 4; i++) End(i * 1000, codex, "Zoom.exe");
    for (int i = 4; i < 24; i++) End(i * 1000, codex);
    Check(End(24000, codex), "excluded app cannot keep call alive");
}
finally { settings.Delete(true); }

var end = new CallEndDetector();
bool Poll(int from, int through, bool active)
{
    bool notified = false;
    for (int t = from; t <= through; t++) notified |= end.Update(t * 1000L, active);
    return notified;
}
Check(!Poll(0, 25, false), "no call during recording");
Check(!Poll(26, 27, true) && !Poll(28, 50, false), "ignore brief microphone use");
Check(!Poll(51, 56, true) && !Poll(57, 76, false), "no premature end");
Check(!Poll(77, 80, true) && !Poll(81, 100, false), "resume resets end timer");
Check(Poll(101, 101, false) && end.PromptVisible && !Poll(102, 140, false), "one prompt after 20 seconds");
Check(!Poll(141, 145, true) && !end.PromptVisible, "resume hides banner");
Check(!Poll(146, 150, false) && !Poll(200, 219, false) && Poll(220, 220, false), "scan gap and second call");
end.Reset();
Check(!end.PromptVisible && !Poll(221, 250, false), "new recording resets previous call");
Poll(251, 255, true);
Poll(256, 270, false);
end.Reset();
Check(!Poll(271, 300, false), "stop cancels pending prompt");
Check(Releases.Parse("a\trefs/tags/v1.10.0\nb\trefs/tags/v1.9.9\nc\trefs/tags/v2.0.0-beta") == new Version(1, 10, 0), "stable numeric versions only");
try { Releases.Parse("bad"); throw new Exception(); } catch (FormatException) { Console.WriteLine("OK invalid response"); }
if (args.Contains("--online")) Console.WriteLine("GitHub latest: " + await Releases.Latest());

if (args.Contains("--package"))
{
    var package = Path.GetFullPath(args[Array.IndexOf(args, "--package") + 1]);
    var version = Version.Parse(args[Array.IndexOf(args, "--package") + 2]);
    var dir = Directory.CreateTempSubdirectory("CallRecorderTests-").FullName;
    try
    {
        string staged = Path.Combine(dir, "staged.exe");
        Installer.Verify(package, version, staged);
        Check(File.Exists(staged), "signed release");
        File.Delete(staged);
        try { Installer.Verify(package, new Version(version.Major + 1, 0, 0), staged); throw new Exception(); }
        catch (InvalidDataException) { Console.WriteLine("OK version mismatch"); }
        File.Delete(staged);
        var bytes = File.ReadAllBytes(Path.Combine(package, "package.zip"));
        bytes[0] ^= 1;
        File.WriteAllBytes(Path.Combine(dir, "package.zip"), bytes);
        File.Copy(Path.Combine(package, "package.sig"), Path.Combine(dir, "package.sig"));
        try { Installer.Verify(dir, version, staged); throw new Exception(); }
        catch (InvalidDataException) { Check(!File.Exists(staged), "reject tampered archive before extraction"); }
        string old = Path.Combine(dir, "Recorder.exe");
        File.WriteAllText(old, "previous");
        File.WriteAllText(staged, "invalid");
        try { await Installer.Switch(old, staged); throw new Exception(); }
        catch (System.ComponentModel.Win32Exception) { Check(File.ReadAllText(old) == "previous", "rollback after failed launch"); }
    }
    finally { Directory.Delete(dir, true); }
}
if (args.Contains("--download"))
{
    var version = Version.Parse(args[Array.IndexOf(args, "--download") + 1]);
    var dir = Directory.CreateTempSubdirectory("CallRecorderDownload-").FullName;
    try
    {
        var staged = Path.Combine(dir, "Recorder.exe");
        await Installer.Fetch(version, staged);
        Console.WriteLine("Verified downloaded EXE SHA256 " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(staged))));
    }
    finally { Directory.Delete(dir, true); }
}

var autoDir = Directory.CreateTempSubdirectory("AutoRulesTest-");
try
{
    var location = Path.Combine(autoDir.FullName, "rules.json");
    var rules = new AutoRules(location);
    Check(!rules.Items.Any(), "no automatic apps by default");
    rules.Set("Voice.exe", 0);
    rules.Set("Video.exe", 1);
    var restored = new AutoRules(location);
    Check(restored.Mode("voice.exe") == 0 && restored.Mode("Video.exe") == 1 && restored.Mode("other.exe") == null, "persistent app capture modes");
    restored.Set("Voice.exe", null);
    Check(new AutoRules(location).Mode("voice.exe") == null, "disable rule");
    File.WriteAllText(location, "bad");
    Check(!new AutoRules(location).Items.Any(), "corrupt rules fail closed");
}
finally { autoDir.Delete(true); }
var session = new AutoSession();
(string? Start, bool Stop) Step(int t, params string[] apps) => session.Update(t * 1000, apps, session.Owner != null);
Check(Step(0, "A") == default && Step(1, "A") == default && Step(2) == default, "brief mic use");
Check(Step(3, "A") == default && Step(4, "A") == default && Step(5, "A") == default && Step(6, "a").Start == "a", "start after 3s for same app");
session.Started("a");
for (int t = 7; t < 26; t++) CheckNoAction(t, "B");
void CheckNoAction(int t, params string[] apps) { if (Step(t, apps) != default) throw new Exception("unexpected action " + t); }
Check(Step(26, "A") == default, "temporary mute");
for (int t = 27; t < 47; t++) CheckNoAction(t, "B");
Check(Step(47, "B").Stop, "other selected app cannot prolong recording");
session.Stopped(47000);
for (int t = 48; t < 51; t++) CheckNoAction(t, "B");
Check(Step(51, "B").Start == "B", "next selected app");
session.Started("B");
session.Stopped(52000);
for (int t = 53; t < 75; t++) CheckNoAction(t, "B");
for (int t = 75; t < 88; t++) CheckNoAction(t);
for (int t = 88; t < 91; t++) CheckNoAction(t, "B");
Check(Step(91, "B").Start == "B", "manual stop stays stopped until next call");
var manual = new AutoSession();
for (int t = 0; t < 70; t++) if (manual.Update(t * 1000, t < 12 ? ["A"] : [], true) != default) throw new Exception("manual recording interrupted");
Check(manual.Owner == null, "manual recording remains manual");
