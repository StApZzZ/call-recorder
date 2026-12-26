using System.Diagnostics;

sealed class AppPicker : Form
{
    record Entry(string Id, string Name, bool VisibleWindow);
    readonly AppExclusions rules;
    readonly AutoRules? automatic;
    readonly Action<string, int?>? setMode;
    public bool IsAutomatic => automatic != null;
    readonly Action<string, bool> change;
    readonly TextBox query = new() { PlaceholderText = "Поиск по названию или EXE", BorderStyle = BorderStyle.None, AccessibleName = "Поиск приложений" };
    readonly CheckBox background = new() { Text = "Показывать фоновые процессы", AutoSize = true };
    readonly Panel list = new() { BackColor = Color.White };
    readonly VScrollBar scrollBar = new() { Dock = DockStyle.Right, SmallChange = 1, LargeChange = 4 };
    bool moving;
    void MoveRows(int delta)
    {
        if (!scrollBar.Visible) return;
        scrollBar.Value = Math.Clamp(scrollBar.Value + delta, 0, Math.Max(0, scrollBar.Maximum - 3));
    }
    readonly Label hint = new() { ForeColor = Design.Muted };
    readonly SoftButton running, excluded, refresh;
    Entry[] apps = [];
    readonly List<(Label badge, Label name, Label detail, SoftButton toggle)> pool = new();
    readonly Label empty = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Design.Muted };
    readonly Font badgeFont = new("Segoe UI", 12, FontStyle.Bold), rowFont = new("Segoe UI", 10, FontStyle.Bold), detailFont = new("Segoe UI", 9);
    protected override void Dispose(bool disposing)
    {
        if (disposing) { badgeFont.Dispose(); rowFont.Dispose(); detailFont.Dispose(); }
        base.Dispose(disposing);
    }
    bool savedOnly, scanning;

    static Entry[] Scan()
    {
        var result = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        using var self = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                try
                {
                    if (p.Id == self.Id || p.SessionId != self.SessionId || p.ProcessName.Equals(self.ProcessName, StringComparison.OrdinalIgnoreCase)) continue;
                    bool visible = p.MainWindowHandle != IntPtr.Zero;
                    string? path = null;
                    try { path = p.MainModule?.FileName; } catch (System.ComponentModel.Win32Exception) { }
                    string id = AppExclusions.Identify(path, p.ProcessName);
                    if (id.Length == 0 || result.TryGetValue(id, out var prior) && (prior.VisibleWindow || !visible)) continue;
                    string name = AppExclusions.Label(id);
                    if (visible && path != null && id.EndsWith(".exe") && Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\"))
                    {
                        try
                        {
                            var title = FileVersionInfo.GetVersionInfo(path).ProductName;
                            if (!string.IsNullOrWhiteSpace(title)) name = title.Trim();
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
                    }
                    result[id] = new(id, name, visible);
                }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            }
        return result.Values.OrderByDescending(a => a.VisibleWindow).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    T Add<T>(T c, int x, int y, int w, int h) where T : Control
    {
        c.SetBounds(x, y, w, h); Controls.Add(c); return c;
    }
    public AppPicker(AppExclusions exclusions, Action<string, bool> apply, Icon logo, AutoRules? auto = null, Action<string, int?>? configure = null)
    {
        automatic = auto; setMode = configure;
        string title = IsAutomatic ? "Автозапись" : "Исключения";
        SuspendLayout(); rules = exclusions; change = apply;
        Text = "Созвоны  ·  " + title; Icon = logo; BackColor = Design.Canvas; ForeColor = Design.Ink;
        Font = new Font("Segoe UI", 10); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(544, 592); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen; DoubleBuffered = true;
        Add(new Label { Text = title, Font = new Font("Segoe UI", 19, FontStyle.Bold) }, 22, 16, 330, 42);
        refresh = Add(new SoftButton { Text = "Обновить", ForeColor = Design.Accent }, 399, 20, 121, 36);
        Add(new Label { Text = IsAutomatic ? "Старт через 3 с работы микрофона, стоп через 20 с паузы." : "Какие приложения не должны вызывать напоминания?", ForeColor = Design.Muted }, 25, 64, 495, 25);
        running = Add(new SoftButton { Text = "Запущенные" }, 24, 101, 244, 39);
        excluded = Add(new SoftButton(), 276, 101, 244, 39);
        Add(query, 63, 164, 440, 26); list.Controls.Add(empty);
        list.Controls.Add(scrollBar);
        scrollBar.ValueChanged += (_, _) => { if (!moving) Render(true); };
        list.MouseWheel += (_, e) => MoveRows(-Math.Sign(e.Delta));
        Add(background, 25, 204, 490, 28);
        Add(list, 24, 239, 496, 285);
        Add(hint, 25, 539, 497, 49);
        running.Click += (_, _) => SelectTab(false);
        excluded.Click += (_, _) => SelectTab(true);
        query.TextChanged += (_, _) => Render();
        background.CheckedChanged += (_, _) => Render();
        refresh.Click += async (_, _) => await RefreshList();
        Shown += async (_, _) => { query.Focus(); await RefreshList(); };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); if (e.KeyCode == Keys.PageDown) MoveRows(4); if (e.KeyCode == Keys.PageUp) MoveRows(-4); };
        ResumeLayout(true); Render();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.ScaleTransform(DeviceDpi / 96f, DeviceDpi / 96f);
        Design.Fill(e.Graphics, new Rectangle(24, 152, 496, 43), 11, Color.White);
        using var pen = new Pen(Design.Muted, 1.8f);
        e.Graphics.DrawEllipse(pen, 39, 165, 12, 12);
        e.Graphics.DrawLine(pen, 49, 175, 55, 181);
    }
    void SelectTab(bool saved)
    {
        savedOnly = saved; query.Clear(); Render(); query.Focus();
    }
    void Choose(SoftButton button, string id)
    {
        if (automatic == null) { change(id, !rules.Items.Contains(id, StringComparer.OrdinalIgnoreCase)); return; }
        var menu = new ContextMenuStrip();
        menu.Items.Add("Только звук", null, (_, _) => setMode!(id, 0));
        menu.Items.Add("Весь выбранный экран и звук", null, (_, _) => setMode!(id, 1));
        if (automatic.Mode(id) != null) menu.Items.Add("Отключить автозапись", null, (_, _) => setMode!(id, null));
        menu.Closed += (_, _) => { if (IsHandleCreated) BeginInvoke(menu.Dispose); else menu.Dispose(); };
        menu.Show(button, 0, button.Height);
    }
    async Task RefreshList()
    {
        if (scanning) return;
        scanning = true; refresh.Enabled = false; Render();
        try { apps = await Task.Run(Scan); }
        catch (Exception) { if (!IsDisposed) MessageBox.Show(this, "Не удалось получить список программ. Нажмите «Обновить»."); }
        finally { scanning = false; if (!IsDisposed) { refresh.Enabled = true; Render(); } }
    }
    public void Render(bool retain = false)
    {
        if (IsDisposed) return;
        var saved = (automatic?.Items ?? rules.Items).ToHashSet(StringComparer.OrdinalIgnoreCase);
        excluded.Text = (IsAutomatic ? "Включено" : "Исключённые") + $"  ·  {saved.Count}";
        running.BackColor = excluded.ForeColor = savedOnly ? Color.White : Design.Accent;
        excluded.BackColor = running.ForeColor = savedOnly ? Design.Accent : Color.White;
        background.Visible = !savedOnly;
        var rows = savedOnly ? saved.Select(id => apps.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            ?? new Entry(id, AppExclusions.Label(id), false)).OrderBy(a => a.Name) : apps.Where(a => background.Checked || a.VisibleWindow);
        string term = query.Text.Trim();
        var visible = rows.Where(a => a.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || a.Id.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
        int Y(int px) => px * DeviceDpi / 96;
        int scroll = retain ? Math.Min(scrollBar.Value, Math.Max(0, visible.Length - 4)) : 0;
        moving = true;
        scrollBar.Maximum = Math.Max(3, visible.Length - 1);
        scrollBar.Value = scroll;
        scrollBar.Visible = visible.Length > 4;
        moving = false;
        list.SuspendLayout();

        empty.Visible = false;
        list.SetBounds(list.Left, Y(savedOnly ? 208 : 239), list.Width, Y(savedOnly ? 316 : 285));
        int i = 0;
        foreach (var row in visible.Skip(scroll).Take(4))
        {
            bool ignored = saved.Contains(row.Id);
            int y = Y((savedOnly ? 5 : 3) + (savedOnly ? 76 : 69) * i++);
            int width = list.Width - SystemInformation.VerticalScrollBarWidth;
            if (i > pool.Count)
            {
                var badge = new Label { TextAlign = ContentAlignment.MiddleCenter, Font = badgeFont, UseMnemonic = false };
                var name = new Label { Font = rowFont, UseMnemonic = false, AutoEllipsis = true };
                var detail = new Label { UseMnemonic = false, AutoEllipsis = true, ForeColor = Design.Muted, Font = detailFont };
                var toggle = new SoftButton();
                toggle.Click += (_, _) =>
                {
                    if (toggle.Tag is string id) Choose(toggle, id);
                };
                pool.Add((badge, name, detail, toggle));
                list.Controls.AddRange([badge, name, detail, toggle]);
            }
            var line = pool[i - 1];
            line.badge.Bounds = new Rectangle(Y(12), y + Y(14), Y(40), Y(40));
            line.badge.Text = row.Name[..1].ToUpperInvariant();
            line.badge.BackColor = ignored ? Design.Soft : Color.FromArgb(220, 246, 238);
            line.badge.ForeColor = ignored ? Design.Accent : Color.FromArgb(16, 109, 92);
            line.name.Bounds = new Rectangle(Y(64), y + Y(10), width - Y(220), Y(24));
            line.name.Text = row.Name;
            line.detail.Bounds = new Rectangle(Y(64), y + Y(35), width - Y(220), Y(23));
            line.detail.Text = row.Id;
            line.toggle.Bounds = new Rectangle(width - Y(145), y + Y(14), Y(134), Y(39));
            line.toggle.ForeColor = ignored ? Design.Muted : Design.Accent;
            line.toggle.BackColor = ignored ? Design.Canvas : Design.Soft;
            line.toggle.Text = ignored ? "Вернуть" : "+ Исключить";
            line.toggle.AccessibleName = (ignored ? "Вернуть " : "Исключить ") + row.Name;
            if (IsAutomatic)
            {
                bool blocked = rules.Items.Contains(row.Id, StringComparer.OrdinalIgnoreCase);
                line.toggle.Enabled = !blocked;
                line.toggle.Text = blocked ? "Исключено" : automatic!.Mode(row.Id) switch { 0 => "Звук  ▾", 1 => "Экран + звук  ▾", _ => "+ Включить" };
                line.toggle.AccessibleName = row.Name + " — " + line.toggle.Text;
                line.toggle.BackColor = ignored ? Design.Accent : Design.Soft;
                line.toggle.ForeColor = ignored ? Color.White : Design.Accent;
            }
            line.toggle.Tag = row.Id;
            line.badge.Visible = line.name.Visible = line.detail.Visible = line.toggle.Visible = true;
        }
        foreach (var line in pool.Skip(i)) line.badge.Visible = line.name.Visible = line.detail.Visible = line.toggle.Visible = false;
        empty.Text = scanning ? "Получаю список…" : term.Length > 0 ? "Нет совпадений" : savedOnly ? (IsAutomatic ? "Автозапись пока не настроена" : "Исключений пока нет") : "Нет приложений с открытыми окнами";
        empty.Visible = i == 0;
        list.ResumeLayout(true);

        hint.Text = IsAutomatic ? "Любой доступ к микрофону, включая диктовку и все вкладки браузера. Записывается весь звук выхода." : "Правило действует для всего приложения, включая все вкладки браузера. Звук в записи останется.";
    }
}
