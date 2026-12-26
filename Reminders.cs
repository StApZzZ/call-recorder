partial class Calls
{
    readonly CallEndDetector ending = new();
    CallDetector detector = new();
    readonly AppExclusions exclusions = new();
    readonly ToolStripMenuItem ignoredMenu = new("Исключённые приложения");
    AppPicker? picker;
    readonly AutoRules automatic = new();
    readonly AutoSession session = new();
    long? scanFailure;
    void ConfigureAuto(string id, int? mode)
    {
        if (mode != null && exclusions.Items.Contains(id, StringComparer.OrdinalIgnoreCase)) return;
        try { automatic.Set(id, mode); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { MessageBox.Show("Не удалось сохранить автозапись. " + ex.Message, "Созвоны"); return; }
        if (mode != null) Dismiss();
        picker?.Render(true);
        if (mode == null && string.Equals(session.Owner, id, StringComparison.OrdinalIgnoreCase)) _ = Stop();
    }
    void ShowPicker(bool auto = false)
    {
        if (picker is { IsDisposed: false } && picker.IsAutomatic != auto) picker.Close();
        if (picker is { IsDisposed: false }) { picker.WindowState = FormWindowState.Normal; picker.Activate(); return; }
        picker = new AppPicker(exclusions, ChangeExclusion, idleIcon, auto ? automatic : null, ConfigureAuto);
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
        try { if (ignore && automatic.Mode(app) != null) automatic.Set(app, null); exclusions.Set(app, ignore); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("Не удалось сохранить исключения. " + e.Message, "Созвоны");
            return;
        }
        if (ignore) { Dismiss(); if (string.Equals(session.Owner, app, StringComparison.OrdinalIgnoreCase)) _ = Stop(); }
        bannerUntil = 0;
        detector = new CallDetector();
        if (picker is { IsDisposed: false }) { picker.Render(true); return; }
        icon.ShowBalloonTip(4000, "Созвоны", AppExclusions.Label(app) + (ignore ?
            " больше не вызывает напоминаний. Вернуть их можно в меню трея." : " снова вызывает напоминания."), ToolTipIcon.Info);
    }
    readonly CheckBox remind = new() { Checked = true, Text = "Напоминания" };
    long nextScan, bannerUntil;
    bool scanning, suspended;
    void SetupReminders()
    {
        Put(remind, 26, 551, 190, 32); FormClosed += (_, _) => picker?.Close();
        icon.Visible = true;
        icon.BalloonTipClicked += (_, _) => RestoreWindow();
        icon.DoubleClick += (_, _) => RestoreWindow();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Открыть", null, (_, _) => RestoreWindow());
        menu.Items.Add("Автозапись…", null, (_, _) => ShowPicker(true));
        if (automatic.LoadFailed) icon.ShowBalloonTip(5000, "Созвоны", "Не удалось загрузить правила автозаписи.", ToolTipIcon.Warning);
        menu.Items.Add("Настроить исключения…", null, (_, _) => ShowPicker());
        menu.Items.Add(ignoredMenu);
        menu.Opening += (_, _) => RefreshExclusions();
        if (exclusions.LoadFailed) icon.ShowBalloonTip(5000, "Созвоны", "Не удалось прочитать список исключений.", ToolTipIcon.Warning);
        SetupActions(menu); menu.Items.Add("Выход", null, (_, _) => { RestoreWindow(); Close(); });
        icon.ContextMenuStrip = menu;
        remind.CheckedChanged += (_, _) => { Dismiss(); ending.Reset(); bannerUntil = 0; remind.Text = "Напоминания"; };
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
        if (scanning || now < nextScan || switching || busy) return;
        if (!remind.Checked && !automatic.Items.Any() && session.Owner == null) return;
        nextScan = now + 1000;
        scanning = true;
        try
        {
            var recording = mix;
            string[] sessions;
            try { sessions = await Task.Run(CallDetector.MicrophoneApps); }
            catch (Exception)
            {
                if (IsDisposed || switching) return;
                remind.Text = "Микрофон недоступен";
                scanFailure ??= now;
                if (session.Owner != null && now - scanFailure.Value >= 20000) await Stop();
                return;
            }
            if (IsDisposed || switching || recording != mix || busy) return;
            scanFailure = null;
            remind.Text = "Напоминания";
            var apps = exclusions.Filter(sessions);
            var selected = apps.Where(id => automatic.Mode(id) != null).ToArray();
            var decision = session.Update(now, selected, mix != null);
            if (decision.Stop) { await Stop(); return; }
            if (decision.Start is string source && automatic.Mode(source) is int mode)
            {
                QuickStart(mode, source);
                if (mix != null) session.Started(source);
                return;
            }
            if (session.Owner != null || !remind.Checked) return;
            if (mix != null)
            {
                detector.Update(now, apps.Length > 0, true);
                if (ending.Update(now, apps.Length > 0)) PromptStop();
                else if (apps.Length > 0 && notice != null) Dismiss();
                return;
            }
            var normal = apps.Where(id => automatic.Mode(id) == null).ToArray();
            if (selected.Length > 0 || !detector.Update(now, normal.Length > 0, false)) return;
            bannerUntil = Environment.TickCount64 + 30000;
            PromptStart(normal);
        }
        finally { scanning = false; }
    }
}
