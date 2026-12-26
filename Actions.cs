using System.Diagnostics;
using System.Net.NetworkInformation;

partial class Calls
{
    sealed class Notice : Form
    {
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using var brush = new SolidBrush(Design.Accent); e.Graphics.FillRectangle(brush, 0, 0, Width, 4 * DeviceDpi / 96); }
        protected override bool ShowWithoutActivation => true;
        public Notice(string title, string body, params (string label, Action click)[] actions)
        {
            SuspendLayout(); AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            BackColor = Design.Canvas;
            ForeColor = Design.Ink;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            ClientSize = new Size(398, 148);
            Controls.Add(new Label { Text = title, Font = new Font("Segoe UI", 13, FontStyle.Bold), Bounds = new Rectangle(16, 12, 330, 32) });
            Controls.Add(new Label { Text = body, Bounds = new Rectangle(16, 47, 368, 46) });
            var close = new SoftButton { Text = "×", Bounds = new Rectangle(353, 8, 35, 32), FlatStyle = FlatStyle.Flat };
            close.FlatAppearance.BorderSize = 0;
            close.Click += (_, _) => Close();
            Controls.Add(close);
            int x = 16, width = 374 / actions.Length;
            foreach (var item in actions)
            {
                var button = new SoftButton
                {
                    Text = item.label,
                    Bounds = new Rectangle(x, 96, width - 8, 38),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = x == 16 ? Design.Accent : Color.White,
                    ForeColor = x == 16 ? Color.White : ForeColor
                };
                button.FlatAppearance.BorderSize = 0;
                button.Click += (_, _) => { Close(); item.click(); };
                Controls.Add(button);
                x += width;
            }
            Load += (_, _) =>
            {
                var area = Screen.PrimaryScreen!.WorkingArea;
                Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
            };
        }
    }

    Notice? notice;
    long hideAt, nextUpdate;
    bool checking, downloading, switching;
    Version? announced;
    readonly ToolStripMenuItem updates = new("Проверить обновления");
    void Dismiss()
    {
        if (notice is { IsDisposed: false }) notice.Close();
        notice = null;
    }
    void ShowNotice(Notice popup, int seconds = 60)
    {
        Dismiss();
        notice = popup;
        hideAt = Environment.TickCount64 + seconds * 1000;
        popup.ResumeLayout(true); popup.Show();
    }
    int? restoreMode;
    void QuickStart(int mode, string? source = null)
    {
        if (switching || busy || mix != null) return;
        if (suspended) { suspended = false; Reload(); }
        if (fault != null || !action.Enabled)
        {
            SuspendPreview();
            MessageBox.Show("Не удалось подключить устройства. Проверьте настройки звука.", "Созвоны");
            return;
        }
        var previousMode = boxes[2].SelectedIndex;
        boxes[2].SelectedIndex = mode;
        Start();
        if (source != null) { if (mix == null) boxes[2].SelectedIndex = previousMode; else restoreMode = previousMode; }
        if (mix == null) { SuspendPreview(); return; }
        icon.ShowBalloonTip(4000, source == null ? "Запись началась" : "Автозапись • " + AppExclusions.Label(source), mode == 0 ? "Только звук" : "Экран и звук", ToolTipIcon.Info);
    }
    void PromptStart(string[] apps)
    {
        var known = apps.Where(app => app.Length > 0).ToArray();
        string names = string.Join(", ", apps.Select(AppExclusions.Label));
        var popup = new Notice("Начался созвон?", "Микрофон использует " + names.Replace("&", "&&"),
            ("Только звук", () => QuickStart(0)), ("Экран и звук", () => QuickStart(1)));
        if (known.Length > 0)
        {
            popup.ClientSize = new Size(398, 192);
            var ignore = new SoftButton
            {
                Bounds = new Rectangle(16, 140, 366, 38),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                Text = "Не напоминать для " + AppExclusions.Label(known[0]),
                AutoEllipsis = true
            };
            ignore.FlatAppearance.BorderSize = 0;
            popup.Controls.Add(ignore);
            ComboBox? choices = null;
            if (known.Length > 1)
            {
                choices = new ComboBox { Bounds = new Rectangle(16, 145, 178, 32), DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 330 };
                choices.Items.AddRange(known.Select(AppExclusions.Label).ToArray());
                choices.SelectedIndex = 0;
                popup.Controls.Add(choices);
                ignore.Bounds = new Rectangle(203, 140, 179, 38);
                ignore.Text = "Не напоминать";
            }
            ignore.Click += (_, _) => ChangeExclusion(known[choices?.SelectedIndex ?? 0], true);
        }
        ShowNotice(popup);
    }
    void PromptStop()
    {
        var current = mix;
        ShowNotice(new Notice("Созвон закончился?", "Запись продолжается. Сохранить её сейчас?",
            ("Стоп и сохранить", async () => { if (current != null && current == mix) await Stop(); }
        ), ("Продолжить", () => ending.Reset())), 120);
    }
    void SetupActions(ContextMenuStrip menu)
    {
        var audio = menu.Items.Add("Записать звук", null, (_, _) => QuickStart(0));
        var screen = menu.Items.Add("Записать экран и звук", null, (_, _) => QuickStart(1));
        var stop = menu.Items.Add("Остановить и сохранить", null, async (_, _) => await Stop());
        menu.Items.Add(new ToolStripSeparator());
        updates.Click += async (_, _) => await CheckUpdates(true);
        menu.Items.Add(updates);
        menu.Items.Add("Релизы на GitHub", null, (_, _) => OpenReleases());
        menu.Opening += (_, _) =>
        {
            audio.Enabled = screen.Enabled = !busy && mix == null;
            stop.Enabled = !busy && mix != null;
            updates.Enabled = !checking && !downloading && !busy && mix == null;
        };
        timer.Tick += (_, _) =>
        {
            long now = Environment.TickCount64;
            if (notice != null && (notice.IsDisposed || now >= hideAt)) Dismiss();
            if (!checking && !downloading && now >= nextUpdate && !busy && mix == null && notice == null) _ = CheckUpdates(false);
        };
        FormClosed += (_, _) => Dismiss();
    }
    void OpenReleases(Version? version = null)
    {
        try { Process.Start(new ProcessStartInfo(Releases.Page(version)) { UseShellExecute = true }); }
        catch { MessageBox.Show(Releases.Page(version)); }
    }
    async Task CheckUpdates(bool manual)
    {
        if (checking) return;
        checking = true;
        nextUpdate = Environment.TickCount64 + 300000;
        try
        {
            if (!NetworkInterface.GetIsNetworkAvailable()) throw new IOException();
            Version latest = await Task.Run(Releases.Latest);
            if (IsDisposed) return;
            nextUpdate = Environment.TickCount64 + 21600000;
            if (latest <= Releases.Installed)
            {
                if (manual) MessageBox.Show($"Установлена актуальная версия {Releases.Installed}.", "Созвоны");
                return;
            }
            if (mix != null || busy || notice is { IsDisposed: false }) { nextUpdate = Environment.TickCount64 + 60000; return; }
            if (!manual && announced == latest) return;
            announced = latest;
            ShowNotice(new Notice($"Доступна версия {latest}", $"Сейчас установлена {Releases.Installed}. После обновления программа перезапустится в трее.",
                ("Обновить", async () => await Upgrade(latest)), ("Позже", () => { announced = null; nextUpdate = Environment.TickCount64 + 3600000; }
            )));
        }
        catch
        {
            if (manual && !IsDisposed) MessageBox.Show("Проверка не удалась. Проверьте сеть и доступ Git к приватному репозиторию.", "Созвоны");
        }
        finally { checking = false; }
    }

    async Task Upgrade(Version version)
    {
        if (downloading || busy || mix != null || version <= Releases.Installed) return;
        Dismiss();
        downloading = true;
        string exe = Environment.ProcessPath!;
        string staged = exe + "." + Guid.NewGuid().ToString("N") + ".exe";
        try
        {
            updates.Text = "Загружается обновление…";
            icon.ShowBalloonTip(4000, "Созвоны", $"Скачиваю и проверяю версию {version}.", ToolTipIcon.Info);
            await Task.Run(() => Installer.Fetch(version, staged));
            if (IsDisposed) return;
            if (mix != null || busy || notice is { IsDisposed: false })
            {
                announced = null;
                nextUpdate = Environment.TickCount64 + 60000;
                return;
            }
            switching = true;
            timer.Stop();
            Enabled = false;
            icon.Visible = false;
            await Installer.Switch(exe, staged);
            switching = false;
            Close();
        }
        catch
        {
            if (IsDisposed) return;
            switching = false;
            Enabled = true;
            icon.Visible = true;
            timer.Start();
            if (mix == null && !busy && notice is not { IsDisposed: false })
                ShowNotice(new Notice("Обновление не удалось", "Проверьте доступ к GitHub и повторите попытку. Текущая версия работает.",
                    ("Повторить", async () => await Upgrade(version)), ("Открыть релиз", () => OpenReleases(version))));
        }
        finally
        {
            downloading = false;
            if (!IsDisposed) updates.Text = "Проверить обновления";
            try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
