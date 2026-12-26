using System.Drawing.Drawing2D;

static class Design
{
    public static readonly Color Canvas = Color.FromArgb(245, 246, 251), Ink = Color.FromArgb(32, 32, 55),
        Muted = Color.FromArgb(89, 94, 122), Accent = Color.FromArgb(90, 69, 209),
        Soft = Color.FromArgb(235, 232, 255), Red = Color.FromArgb(194, 46, 74);
    public static GraphicsPath Round(Rectangle r, int radius)
    {
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
    public static void Fill(Graphics g, Rectangle r, int radius, Color color)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = Round(r, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, shape);
    }
    public static void Wave(Graphics g, int x, int y, int size, Color color)
    {
        Fill(g, new Rectangle(x, y, size, size), size / 3, color);
        using var pen = new Pen(Color.White, size * .065f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        int i = 0;
        foreach (float h in new[] { .08f, .18f, .29f, .13f, .21f })
        {
            float cx = x + size * (.24f + i++ * .13f);
            g.DrawLine(pen, cx, y + size * (.5f - h), cx, y + size * (.5f + h));
        }
    }
    public static Icon Logo(Color color)
    {
        using var bmp = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(bmp)) Wave(g, 0, 0, 64, color);
        var handle = bmp.GetHicon();
        try { using var tmp = Icon.FromHandle(handle); return (Icon)tmp.Clone(); }
        finally { DestroyIcon(handle); }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
}
sealed class SoftButton : Button
{
    bool hover;
    public SoftButton()
    {
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
        BackColor = Color.White; ForeColor = Design.Ink; UseMnemonic = false;
        DoubleBuffered = true;
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Design.Canvas);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        var bg = !Enabled ? Design.Soft : hover ? ControlPaint.Dark(BackColor, .07f) : BackColor;
        if (hover && Enabled && BackColor != Design.Accent && BackColor != Design.Red) bg = Color.FromArgb(220, 218, 250);
        Design.Fill(g, rect, 10 * DeviceDpi / 96, bg);
        TextRenderer.DrawText(g, Text, Font, Rectangle.Inflate(rect, -5, 0), Enabled ? ForeColor : Design.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(rect, -5, -5));
    }
}
sealed class LevelMeter : Control
{
    int value;
    public int Value { set { if (this.value != value) { this.value = value; Invalidate(); } } }
    public LevelMeter() { DoubleBuffered = true; BackColor = Color.White; }
    protected override void OnPaint(PaintEventArgs e)
    {
        const int n = 48;
        for (int i = 0; i < n; i++)
        {
            var color = i * 1000 >= value * n ? Color.FromArgb(227, 230, 242) : i > 42 ? Color.Coral : i > 34 ? Design.Accent : Color.FromArgb(18, 166, 139);
            Design.Fill(e.Graphics, new Rectangle(i * Width / n, 0, Width / n - 2, Height - 1), 2, color);
        }
    }
}
