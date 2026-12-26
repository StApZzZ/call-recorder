partial class Calls
{
    readonly CallDetector detector = new();
    readonly CheckBox remind = new() { Checked = true, Text = "Напоминать о звонках, пока программа открыта" };
    long nextScan, bannerUntil;
    bool scanning, suspended;
    void SetupReminders()
    {
        Put(remind, 24, 534, 460, 32);
        icon.Visible = true;
        icon.BalloonTipClicked += (_, _) => RestoreWindow();
        icon.DoubleClick += (_, _) => RestoreWindow();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Открыть", null, (_, _) => RestoreWindow());
        menu.Items.Add("Выход", null, (_, _) => { RestoreWindow(); Close(); });
        icon.ContextMenuStrip = menu;
        remind.CheckedChanged += (_, _) => { bannerUntil = 0; remind.Text = "Напоминать о звонках, пока программа открыта"; };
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
            bool active = await Task.Run(CallDetector.OtherMicActive);
            if (IsDisposed || !remind.Checked) return;
            remind.Text = "Напоминать о звонках, пока программа открыта";
            if (!detector.Update(now, active, mix != null || busy)) return;
            bannerUntil = Environment.TickCount64 + 30000;
            icon.ShowBalloonTip(10000, "Начался созвон?", "Другое приложение использует микрофон. Нажмите, чтобы открыть окно записи.", ToolTipIcon.Info);
        }
        catch (Exception)
        {
            if (!IsDisposed) remind.Text = "Поиск звонков недоступен. Проверьте микрофон";
        }
        finally { scanning = false; }
    }
}
