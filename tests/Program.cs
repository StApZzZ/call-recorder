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
Console.WriteLine("Windows microphone session scan: " + CallDetector.OtherMicActive());
