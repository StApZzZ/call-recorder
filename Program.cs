using System.Diagnostics;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using System.Text;
using System.Runtime.InteropServices;

class Mix : IDisposable
{
    const int rate = 24000;
    readonly float[] ring = new float[rate * 10];
    readonly long[] next = new long[2];
    readonly int[] phase = new int[2];
    readonly WaveFileWriter file;
    long written;
    public Mix(string path) { file = new(path, new WaveFormat(rate, 16, 1)); }
    public void Add(float[] data, int count, int hz, int track, double time)
    {
        long pos = (long)(time * rate) - (long)count * rate / hz;
        if (Math.Abs(pos - next[track]) < rate * .055) pos = next[track];
        pos = Math.Max(written, Math.Max(pos, next[track]));
        double sum = 0; int samples = 0;
        for (int i = 0; i < count; i++)
        {
            phase[track] += rate; sum += data[i]; samples++;
            bool emitted = phase[track] >= hz; while (phase[track] >= hz)
            {
                if (pos - written >= ring.Length) throw new IOException("Запись не успевает за звуком.");
                ring[pos++ % ring.Length] += (float)(sum / samples) * .78f;
                phase[track] -= hz;
            }
            if (emitted) { sum = 0; samples = 0; }
        }
        next[track] = pos;
    }
    public void Pump(double time, bool final = false)
    {
        long end = (long)((time - (final ? 0 : .65)) * rate);
        if (final) end = Math.Max(end, next.Max());
        while (written < end)
        {
            int k = (int)(written++ % ring.Length);
            file.WriteSample(Math.Clamp(ring[k], -1f, 1f)); ring[k] = 0;
        }
        file.Flush();
    }
    public void Dispose() => file.Dispose();
}
partial class Calls : Form
{
    readonly Color ink = Design.Ink, blue = Design.Accent;
    readonly Icon idleIcon = Design.Logo(Design.Accent), liveIcon = Design.Logo(Design.Red);
    readonly ComboBox[] boxes = new ComboBox[4];
    readonly LevelMeter[] bars = new LevelMeter[2];
    readonly Label[] levels = new Label[2];
    readonly Label info, clock;
    readonly Button action, refresh;
    readonly string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Созвоны");
    readonly MMDeviceEnumerator devices = new();
    readonly WasapiCapture?[] inputs = new WasapiCapture?[2];
    readonly float[] peak = new float[2];
    readonly long[] heard = new long[2];
    readonly object gate = new();
    readonly Stopwatch elapsed = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    volatile string? fault;
    Mix? mix;
    Process? video;
    string stem = "";
    bool busy, loading;
    readonly NotifyIcon icon = new() { Icon = SystemIcons.Information, Text = "Созвоны" };
    record Device(MMDevice Audio) { public override string ToString() => Audio.FriendlyName; }
    T Put<T>(T c, int x, int y, int w, int h) where T : Control { c.SetBounds(x, y, w, h); Controls.Add(c); return c; }
    Label L(string s, int x, int y, int w, int h, float size = 10, bool bold = false) => Put(new Label { BackColor = Color.Transparent, Text = s, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), TextAlign = ContentAlignment.MiddleLeft }, x, y, w, h);
    Button B(string s, int x, int y, int w, int h, EventHandler click)
    {
        var b = Put(new SoftButton { Text = s, FlatStyle = FlatStyle.Flat, BackColor = Color.White, Cursor = Cursors.Hand }, x, y, w, h); b.FlatAppearance.BorderSize = 0; b.Click += click; return b;
    }
    public Calls()
    {
        SuspendLayout(); Text = "Созвоны " + Releases.Installed; Font = new Font("Segoe UI", 10); ForeColor = ink; BackColor = Design.Canvas; Icon = idleIcon; icon.Icon = idleIcon; DoubleBuffered = true;
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(528, 600); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        L("Созвоны", 82, 15, 220, 48, 20, true); clock = L("00:00:00", 350, 18, 148, 42, 16, true); clock.TextAlign = ContentAlignment.MiddleCenter; clock.ForeColor = blue;
        L("Режим записи", 26, 76, 200, 25, 10, true); L("Экран", 263, 76, 230, 25, 10, true);
        for (int i = 0; i < 4; i++)
        {
            int j = i;
            boxes[i] = Put(new ComboBox { FlatStyle = FlatStyle.Flat, ForeColor = ink, DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 550 }, i == 3 ? 264 : i < 2 ? 41 : 26, i < 2 ? 198 + i * 107 : 106, i < 2 ? 446 : i == 2 ? 220 : 239, 30);
            if (i < 2)
            {
                L(i == 0 ? "Мой микрофон" : "Звук компьютера", 38, 164 + i * 107, 225, 29, 11, true);
                levels[i] = L("", 262, 164 + i * 107, 226, 28); levels[i].TextAlign = ContentAlignment.MiddleRight;
                bars[i] = Put(new LevelMeter(), 41, 233 + i * 107, 446, 9);
                boxes[i].SelectedIndexChanged += (_, _) => { if (!loading) Preview(); };
            }
        }
        boxes[2].Items.AddRange(new object[] { "Только звук", "Экран и звук" }); boxes[2].SelectedIndexChanged += (_, _) => boxes[3].Enabled = boxes[2].SelectedIndex == 1; boxes[2].SelectedIndex = 0;

        info = L("", 28, 368, 472, 55); info.ForeColor = Design.Muted;
        action = B("Начать запись", 24, 431, 480, 54, async (_, _) => { if (mix == null) Start(); else await Stop(); }); action.Font = new Font(Font, FontStyle.Bold); action.ForeColor = Color.White;
        refresh = B("Обновить устройства", 24, 496, 234, 41, (_, _) => Reload());
        B("Папка записей", 270, 496, 234, 41, (_, _) => { try { Directory.CreateDirectory(folder); Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); } catch (Exception e) { MessageBox.Show(e.Message); } });
        B("Автозапись", 211, 548, 139, 38, (_, _) => ShowPicker(true)).ForeColor = blue;
        B("Исключения", 358, 548, 146, 38, (_, _) => ShowPicker()).ForeColor = blue;
        SetupReminders(); ResumeLayout(true);
        timer.Tick += async (_, _) => await Tick();
        FormClosing += async (_, e) => { if (switching || busy) { e.Cancel = true; return; } if (mix != null) { e.Cancel = true; await Stop(); return; } timer.Stop(); Release(); icon.Dispose(); devices.Dispose(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.ScaleTransform(DeviceDpi / 96f, DeviceDpi / 96f);
        Design.Wave(g, 24, 16, 46, blue);
        Design.Fill(g, new Rectangle(344, 17, 160, 45), 16, mix == null ? Design.Soft : Color.MistyRose);
        for (int i = 0; i < 2; i++) Design.Fill(g, new Rectangle(24, 153 + 107 * i, 480, 100), 16, Color.White);
    }
    void Reload()
    {
        loading = true; Release();
        try
        {
            int selected = boxes[3].SelectedIndex; boxes[3].Items.Clear(); int n = 0;
            foreach (var s in Screen.AllScreens) { var r = s.Bounds; boxes[3].Items.Add($"Экран {++n} • {r.Width} × {r.Height}" + (s.Primary ? " (осн.)" : "")); if (s.Primary) boxes[3].SelectedIndex = n - 1; }
            if (selected >= 0 && selected < n) boxes[3].SelectedIndex = selected;
            for (int i = 0; i < 2; i++)
            {
                var b = boxes[i]; string? old = (b.SelectedItem as Device)?.Audio.ID;
                foreach (Device o in b.Items) o.Audio.Dispose(); b.Items.Clear();
                var flow = i == 0 ? DataFlow.Capture : DataFlow.Render;
                using var def = devices.GetDefaultAudioEndpoint(flow, Role.Multimedia);
                foreach (var d in devices.EnumerateAudioEndPoints(flow, DeviceState.Active))
                {
                    int idx = b.Items.Add(new Device(d)); if (d.ID == old || (d.ID == def.ID && b.SelectedIndex < 0)) b.SelectedIndex = idx;
                }
            }
            Preview();
        }
        catch (Exception e) { fault = e.Message; action.Enabled = false; }
        finally { loading = false; }
    }
    void Release()
    {
        for (int i = 0; i < 2; i++) { var c = inputs[i]; inputs[i] = null; c?.Dispose(); }
    }
    void Preview()
    {
        Release(); fault = null; action.Enabled = false;
        try
        {
            for (int i = 0; i < 2; i++)
            {
                int j = i; heard[i] = 0; peak[i] = 0;
                var d = (boxes[i].SelectedItem as Device)?.Audio ?? throw new Exception("Выберите оба устройства.");
                WasapiCapture c = inputs[i] = i == 0 ? new WasapiCapture(d) : new WasapiLoopbackCapture(d);
                var f = c.WaveFormat;
                if (f.Encoding != WaveFormatEncoding.IeeeFloat && !(f.Encoding == WaveFormatEncoding.Pcm && f.BitsPerSample == 16)) throw new Exception("Неподдерживаемый формат " + f);
                c.DataAvailable += (_, a) =>
                {
                    try
                    {
                        var time = elapsed.Elapsed.TotalSeconds;
                        int len = a.BytesRecorded / f.BlockAlign; var data = new float[len]; float p = 0;
                        for (int k = 0; k < len; k++)
                        {
                            for (int ch = 0; ch < f.Channels; ch++)
                            {
                                int off = k * f.BlockAlign + ch * f.BitsPerSample / 8;
                                data[k] += (f.BitsPerSample == 32 ? BitConverter.ToSingle(a.Buffer, off) : BitConverter.ToInt16(a.Buffer, off) / 32768f) / f.Channels;
                            }
                            p = Math.Max(p, Math.Abs(data[k]));
                        }
                        lock (gate)
                        {
                            if (inputs[j] != c) return; peak[j] = Math.Max(peak[j], p); if (p > .0015) heard[j] = Environment.TickCount64;
                            if (mix != null && time > 0) mix.Add(data, len, f.SampleRate, j, time);
                        }
                    }
                    catch (Exception ex) { fault = ex.Message; }
                };
                c.RecordingStopped += (_, e) => { if (inputs[j] == c) fault = e.Exception?.Message ?? "Устройство отключено."; };
                c.StartRecording();
            }
            action.Enabled = true;
        }
        catch (Exception e) { Release(); fault = e.Message; }
        State();
    }
    void State()
    {
        bool on = mix != null;
        action.Text = busy ? "Сохранение…" : on ? "Остановить и сохранить" : "Начать запись";
        action.BackColor = on ? Design.Red : blue; icon.Icon = on ? liveIcon : idleIcon; clock.ForeColor = on ? Design.Red : blue; Invalidate();
        foreach (var b in boxes) b.Enabled = !on && !busy;
        boxes[3].Enabled &= boxes[2].SelectedIndex == 1; refresh.Enabled = !busy && !on;
        action.Enabled = !busy && (on || fault == null); icon.Text = on ? "Созвоны • идёт запись" : "Созвоны • открыть двойным щелчком";
    }
    static Process FF(string args)
    {
        var p = new Process { StartInfo = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links", "ffmpeg.exe"), "-hide_banner -loglevel error -n " + args) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true } };
        p.Start(); p.BeginErrorReadLine(); return p;
    }
    void Start()
    {
        if (switching || busy || mix != null) return;
        try
        {
            Dismiss(); Directory.CreateDirectory(folder); stem = Path.Combine(folder, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff"));
            if (boxes[2].SelectedIndex == 1)
            {
                var r = Screen.AllScreens[boxes[3].SelectedIndex].Bounds;
                video = FF($"-f gdigrab -framerate 15 -offset_x {r.X} -offset_y {r.Y} -video_size {r.Width}x{r.Height} -i desktop -vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -c:v libx264 -preset ultrafast -crf 23 -pix_fmt yuv420p -flush_packets 1 \"{stem}.mkv\"");
            }
            lock (gate) { mix = new Mix(stem + ".wav"); elapsed.Restart(); }
            bannerUntil = 0; saved = null; warned = false; State();
        }
        catch (Exception e) { if (video != null) { if (!video.HasExited) video.Kill(); video.Dispose(); video = null; } MessageBox.Show(e.Message); }
    }
    bool warned;
    async Task Tick()
    {
        _ = PollCalls(); if (suspended) return;
        if (busy) return;
        bool on = mix != null;
        clock.Text = on ? elapsed.Elapsed.ToString(@"hh\:mm\:ss") : "00:00:00";
        string missing = "";
        lock (gate)
        {
            for (int i = 0; i < 2; i++)
            {
                bars[i].Value = (int)(1000 * Math.Min(1, Math.Sqrt(peak[i]))); peak[i] *= .6f;
                long age = heard[i] == 0 ? long.MaxValue : Environment.TickCount64 - heard[i];
                levels[i].Text = age < 1600 ? "Есть сигнал" : age < 15000 ? "Пауза" : "Нет сигнала";
                levels[i].ForeColor = age < 1600 ? Color.SeaGreen : Design.Muted;
                if (age >= 15000) missing += (i == 0 ? "микрофон " : "звук ПК");
            }
            try { if (on) mix!.Pump(elapsed.Elapsed.TotalSeconds); } catch (Exception e) { fault = e.Message; }
        }
        if (video?.HasExited == true) fault = "Остановился захват экрана. Проверьте папку записей.";
        if (fault != null) { info.Text = fault; action.Enabled = false; if (on) await Stop(); return; }
        if (on && ending.PromptVisible)
        {
            info.Text = "Созвон закончился? Запись продолжается. Нажмите «Остановить и сохранить», если разговор завершён.";
            return;
        }
        if (on && elapsed.Elapsed.TotalSeconds >= 15 && missing != "")
        {
            info.Text = "Нет сигнала 15 секунд или дольше. Проверьте " + missing.Trim() + ".";
            if (!warned) { icon.ShowBalloonTip(5000, "Созвоны", info.Text, ToolTipIcon.Warning); warned = true; }
        }
        else
        {
            warned = false;
            info.Text = session.Owner is string source ? $"Автозапись • {AppExclusions.Label(source)}. Остановка через 20 с после освобождения микрофона." : on ? "Идёт запись. Сохраняется весь звук выбранного выхода." : Environment.TickCount64 < bannerUntil ? "Похоже, начался созвон. Проверьте звук и нажмите «Начать запись»." : saved ?? "Скажите пару слов и включите звук на ПК. Проверьте обе шкалы перед записью.";
        }
    }
    string? saved;
    async Task Stop()
    {
        if (busy || mix == null) return;
        session.Stopped(Environment.TickCount64); Dismiss(); ending.Reset(); busy = true; State(); elapsed.Stop(); info.Text = "Сохраняю запись…";
        string? error = fault;
        lock (gate)
        {
            try { using (mix) mix.Pump(elapsed.Elapsed.TotalSeconds, true); } catch (Exception e) { error = e.Message; }
            mix = null; elapsed.Reset();
        }
        saved = "Сохранено в папке записей • " + Path.GetFileName(stem) + ".wav";
        if (video != null)
        {
            try
            {
                using var p = video;
                if (!p.HasExited) { try { p.StandardInput.WriteLine("q"); } catch (IOException) { } if (!await Task.Run(() => p.WaitForExit(15000))) p.Kill(); }
                await p.WaitForExitAsync();
                if (p.ExitCode != 0) throw new Exception("Сбой видео.");
                using var pack = FF($"-i \"{stem}.mkv\" -i \"{stem}.wav\" -map 0:v -map 1:a -c:v copy -c:a aac -b:a 96k \"{stem}.mp4\"");
                await pack.WaitForExitAsync();
                if (pack.ExitCode != 0 || new FileInfo(stem + ".mp4").Length < 1024) throw new Exception("Ошибка сборки MP4.");
                saved = "Сохранено в папке записей • " + Path.GetFileName(stem) + ".mp4";
                if (error == null) { File.Delete(stem + ".mkv"); File.Delete(stem + ".wav"); }
            }
            catch (Exception e) { error = e.Message + " Проверьте исходные файлы в папке записей."; }
            video = null;
        }
        if (restoreMode is int mode) { boxes[2].SelectedIndex = mode; restoreMode = null; }
        busy = false; State(); SuspendPreview(); if (error == null && !Visible) icon.ShowBalloonTip(5000, "Запись сохранена", saved!, ToolTipIcon.Info); if (error != null) MessageBox.Show(error, "Проверьте запись");
    }
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--test" && args[1] == "work/check.wav")
        {
            using var m = new Mix(args[1]);
            using var dev = new MMDeviceEnumerator();
            foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
            {
                using var d = dev.GetDefaultAudioEndpoint(flow, Role.Multimedia);
                using WasapiCapture cap = flow == DataFlow.Render ? new WasapiLoopbackCapture(d) : new WasapiCapture(d);
                File.AppendAllText(args[1] + ".txt", cap.WaveFormat.Encoding + " " + cap.WaveFormat + "\n");
            }
            for (int i = 0; i < 40; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    int hz = j == 0 ? 48000 : 44100; if (j == 1 && i < 20) continue;
                    m.Add(Enumerable.Range(0, hz / 10).Select(k => (float)(.25 * Math.Sin(2 * Math.PI * k * (440 + j * 220) / hz))).ToArray(), hz / 10, hz, j, (i + 1) * .1);
                }
                m.Pump((i + 1) * .1);
            }
            m.Pump(4, true); return;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
        bool tray = args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset,
            @"Local\StApZzZ.CallRecorder.Show", out bool first);
        var handoff = Environment.GetEnvironmentVariable(Installer.ReadyVariable);
        Environment.SetEnvironmentVariable(Installer.ReadyVariable, null);
        using var ready = tray && Guid.TryParseExact(handoff, "N", out var id) &&
            EventWaitHandle.TryOpenExisting(Installer.EventName(id), out var handle) ? handle : null;
        if (!first && ready == null)
        {
            if (!tray) signal.Set();
            return;
        }
        using var window = new Calls();
        window.suspended = true;
        window.FormClosed += (_, _) => Application.ExitThread();
        // Keep the form hidden at sign-in, but create its handle so tray Exit works.
        _ = window.Handle;
        window.timer.Tick += (_, _) => { if (signal.WaitOne(0)) window.RestoreWindow(); };
        if (ready != null)
        {
            bool notified = false;
            window.timer.Tick += (_, _) =>
            {
                if (notified) return;
                notified = true;
                ready.Set();
                window.icon.ShowBalloonTip(5000, "Созвоны обновлены", $"Установлена версия {Releases.Installed}.", ToolTipIcon.Info);
            };
        }
        window.timer.Start();
        if (!tray) window.RestoreWindow();
        Application.Run();
    }
}
