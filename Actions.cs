using System.Diagnostics;
using System.Net.NetworkInformation;

partial class Calls
{
    sealed class Notice : Form
    {
        protected override bool ShowWithoutActivation => true;
        public Notice(string title, string body, params (string label, Action click)[] actions)
        {
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            BackColor = Color.FromArgb(238, 244, 255);
            ForeColor = Color.FromArgb(25, 39, 62);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            ClientSize = new Size(398, 148);
            Controls.Add(new Label { Text = title, Font = new Font("Segoe UI", 13, FontStyle.Bold), Bounds = new Rectangle(16, 12, 330, 32) });
            Controls.Add(new Label { Text = body, Bounds = new Rectangle(16, 47, 368, 46) });
            var close = new Button { Text = "×", Bounds = new Rectangle(353, 8, 35, 32), FlatStyle = FlatStyle.Flat };
            close.FlatAppearance.BorderSize = 0;
            close.Click += (_, _) => Close();
            Controls.Add(close);
            int x = 16, width = 374 / actions.Length;
            foreach (var item in actions)
            {
                var button = new Button
                {
                    Text = item.label,
                    Bounds = new Rectangle(x, 96, width - 8, 38),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = x == 16 ? Color.FromArgb(37, 84, 199) : Color.White,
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
    bool checking;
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
        popup.Show();
    }
    void QuickStart(int mode)
    {
        if (busy || mix != null) return;
        if (suspended) { suspended = false; Reload(); }
        if (fault != null || !action.Enabled)
        {
            SuspendPreview();
            MessageBox.Show("Не удалось подключить устройства. Проверьте настройки звука.", "Созвоны");
            return;
        }
        boxes[2].SelectedIndex = mode;
        Start();
        if (mix == null) { SuspendPreview(); return; }
        icon.ShowBalloonTip(4000, "Запись началась", mode == 0 ? "Только звук" : "Экран и звук", ToolTipIcon.Info);
    }
    void PromptStart()
    {
        ShowNotice(new Notice("Начался созвон?", "Начать запись? Остановить её можно в меню значка «Созвоны».",
            ("Только звук", () => QuickStart(0)), ("Экран и звук", () => QuickStart(1))));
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
            updates.Enabled = !checking;
        };
        timer.Tick += (_, _) =>
        {
            long now = Environment.TickCount64;
            if (notice != null && (notice.IsDisposed || now >= hideAt)) Dismiss();
            if (!checking && now >= nextUpdate && !busy && mix == null && notice == null) _ = CheckUpdates(false);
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
            if (manual) { OpenReleases(latest); return; }
            if (mix != null || busy || notice != null) { nextUpdate = Environment.TickCount64 + 60000; return; }
            if (announced == latest) return;
            announced = latest;
            ShowNotice(new Notice($"Доступна версия {latest}", $"Установлена версия {Releases.Installed}. Обновление можно скачать с GitHub.",
                ("Открыть релиз", () => OpenReleases(latest)), ("Позже", () => { announced = null; nextUpdate = Environment.TickCount64 + 3600000; }
            )));
        }
        catch
        {
            if (manual && !IsDisposed) MessageBox.Show("Проверка не удалась. Проверьте сеть и доступ Git к приватному репозиторию.", "Созвоны");
        }
        finally { checking = false; }
    }
}
