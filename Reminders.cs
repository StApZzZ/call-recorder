partial class Calls
{
    readonly CallEndDetector ending = new();
    CallDetector detector = new();
    readonly AppExclusions exclusions = new();
    readonly ToolStripMenuItem ignoredMenu = new("Исключённые приложения");
    AppPicker? picker;
    void ShowPicker()
    {
        if (picker is { IsDisposed: false }) { picker.WindowState = FormWindowState.Normal; picker.Activate(); return; }
        picker = new AppPicker(exclusions, ChangeExclusion, idleIcon);
        picker.Show();
    }
    void RefreshExclusions()
    {
        foreach (var item in ignoredMenu.DropDownItems.Cast<ToolStripItem>().ToArray()) item.Dispose();
        foreach (var app in exclusions.Items)
            ignoredMenu.DropDownItems.Add("Вернуть уведомления для " + AppExclusions.Label(app).Replace("&", "&&"),
                null, (_, _) => ChangeExclusion(app, false));
        if (ignoredMenu.DropDownItems.Count == 0)
            ignoredMenu.DropDownItems.Add("Список пуст").Enabled = false;
    }
    void ChangeExclusion(string app, bool ignore)
    {
        try { exclusions.Set(app, ignore); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("Не удалось сохранить исключения. " + e.Message, "Созвоны");
            return;
        }
        if (ignore) Dismiss();
        bannerUntil = 0;
        detector = new CallDetector();
        if (picker is { IsDisposed: false }) { picker.Render(true); return; }
        icon.ShowBalloonTip(4000, "Созвоны", AppExclusions.Label(app) + (ignore ?
            " больше не вызывает напоминаний. Вернуть их можно в меню трея." : " снова вызывает напоминания."), ToolTipIcon.Info);
    }
    readonly CheckBox remind = new() { Checked = true, Text = "Напоминать о начале и конце звонка" };
    long nextScan, bannerUntil;
    bool scanning, suspended;
    void SetupReminders()
    {
        Put(remind, 26, 551, 324, 32); FormClosed += (_, _) => picker?.Close();
        icon.Visible = true;
        icon.BalloonTipClicked += (_, _) => RestoreWindow();
        icon.DoubleClick += (_, _) => RestoreWindow();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Открыть", null, (_, _) => RestoreWindow());
        menu.Items.Add("Настроить исключения…", null, (_, _) => ShowPicker());
        menu.Items.Add(ignoredMenu);
        menu.Opening += (_, _) => RefreshExclusions();
        if (exclusions.LoadFailed) icon.ShowBalloonTip(5000, "Созвоны", "Не удалось прочитать список исключений.", ToolTipIcon.Warning);
        SetupActions(menu); menu.Items.Add("Выход", null, (_, _) => { RestoreWindow(); Close(); });
        icon.ContextMenuStrip = menu;
        remind.CheckedChanged += (_, _) => { Dismiss(); ending.Reset(); bannerUntil = 0; remind.Text = "Напоминать о начале и конце звонка"; };
        Resize += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized) return;
            Hide();
            SuspendPreview();
        };
    }
    void SuspendPreview()
    {
        if (mix != null || busy || Visible || suspended) return;
        suspended = true;
        Release();
    }
    void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        if (suspended) { suspended = false; Reload(); }
        Activate();
    }
    async Task PollCalls()
    {
        long now = Environment.TickCount64;
        if (!remind.Checked || scanning || now < nextScan) return;
        nextScan = now + 1000;
        scanning = true;
        try
        {
            var recording = mix;
            var sessions = await Task.Run(CallDetector.MicrophoneApps);
            if (IsDisposed || switching || !remind.Checked) return;
            var apps = exclusions.Filter(sessions);
            bool active = apps.Length > 0;
            remind.Text = "Напоминать о начале и конце звонка";
            if (recording != mix || busy) return;
            bool started = detector.Update(now, active, mix != null);
            if (mix != null)
            {
                if (ending.Update(now, active)) PromptStop(); else if (active && notice != null) Dismiss();
                return;
            }
            if (!started) return;
            bannerUntil = Environment.TickCount64 + 30000;
            PromptStart(apps);
        }
        catch (Exception)
        {
            if (!IsDisposed) remind.Text = "Поиск звонков недоступен. Проверьте микрофон";
        }
        finally { scanning = false; }
    }
}
