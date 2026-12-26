using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

internal static class Installer
{
    const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE5rScRHCrsQMl+4+asOL2KFk4ElLVAKs+0OJpUFA2OUaTf+w3QtKTaMQGmaC9S06AevRzeXW7orj7pnBrceEoxA==";
    public const string ReadyVariable = "CALLRECORDER_UPDATE_READY";
    public static string EventName(Guid id) => @"Local\StApZzZ.CallRecorder.Ready." + id.ToString("N");

    public static void Verify(string folder, Version version, string staged)
    {
        if (version <= Releases.Installed) throw new InvalidDataException();
        using var verifier = ECDsa.Create();
        verifier.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
        using var file = File.OpenRead(Path.Combine(folder, "package.zip"));
        var signature = File.ReadAllBytes(Path.Combine(folder, "package.sig"));
        if (file.Length > 64000000 || !verifier.VerifyData(file, signature, HashAlgorithmName.SHA256))
            throw new InvalidDataException();
        file.Position = 0;
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        var entry = zip.Entries.Single(e => e.FullName == "Recorder.exe");
        if (entry.Length > 64000000) throw new InvalidDataException();
        entry.ExtractToFile(staged);
        var info = FileVersionInfo.GetVersionInfo(staged);
        if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != version)
            throw new InvalidDataException();
    }

    public static async Task Fetch(Version version, string staged)
    {
        string folder = Path.Combine(Path.GetTempPath(), "CallRecorder-" + Guid.NewGuid().ToString("N"));
        try
        {
            await Releases.Download(folder);
            Verify(folder, version, staged);
        }
        finally
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                        File.SetAttributes(f, FileAttributes.Normal);
                    Directory.Delete(folder, true);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // Keep the old process alive until the new tray's message loop is responsive.
    public static async Task Switch(string exe, string staged)
    {
        var id = Guid.NewGuid();
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, EventName(id));
        var start = new ProcessStartInfo(exe, "--tray") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        start.Environment[ReadyVariable] = id.ToString("N");
        string backup = exe + ".previous";
        File.Move(exe, backup, true);
        Process? child = null;
        try
        {
            File.Move(staged, exe);
            child = Process.Start(start) ?? throw new IOException();
            for (int i = 0; i < 200 && !child.HasExited; i++)
            {
                if (ready.WaitOne(0)) return;
                await Task.Delay(100);
            }
            throw new IOException("Tray failed to start");
        }
        catch
        {
            if (child is { HasExited: false }) { child.Kill(); await child.WaitForExitAsync(); }
            for (int i = 0; ; i++)
            {
                try { File.Move(backup, exe, true); break; }
                catch (IOException) when (i < 20) { await Task.Delay(200); }
            }
            throw;
        }
        finally { child?.Dispose(); }
    }
}
