// DDC Monitor Tray - control an external monitor's brightness, volume, contrast, sharpness and mute over DDC/CI.
// Build: run build.ps1 in the repo root (uses the csc.exe that ships with Windows)
// License: MIT
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Ddc
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PM { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string d; }
    delegate bool EnumProc(IntPtr m, IntPtr dc, IntPtr r, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EnumProc cb, IntPtr p);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PM[] a);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, PM[] a);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte c, out uint t, out uint cur, out uint max);
    [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte c, uint v);

    static readonly object Lock = new object();
    static PM[] mons = new PM[0];
    static IntPtr target = IntPtr.Zero;

    // Finds the first monitor that answers DDC/CI (skips laptop panels).
    public static bool Refresh()
    {
        lock (Lock)
        {
            var old = mons;
            mons = Enumerate();
            // dxva2 can hand out physical-monitor handle 0, and DDC calls on handle 0 fail.
            // Opening a second set (while the first is still open) yields non-zero handles.
            if (Array.Exists(mons, m => m.h == IntPtr.Zero)) { if (zeroHolder == null) zeroHolder = mons; else DestroyPhysicalMonitors((uint)mons.Length, mons); mons = Enumerate(); }
            if (old.Length > 0 && old != zeroHolder) DestroyPhysicalMonitors((uint)old.Length, old);
            target = IntPtr.Zero;
            for (int attempt = 0; attempt < 5 && target == IntPtr.Zero; attempt++)
            {
                foreach (var m in mons)
                {
                    uint t, c, x;
                    if (m.h != IntPtr.Zero && GetVCPFeatureAndVCPFeatureReply(m.h, 0x10, out t, out c, out x)) { target = m.h; break; }
                }
                if (target == IntPtr.Zero) Thread.Sleep(150);
            }
            var sb = new System.Text.StringBuilder();
            foreach (var m in mons) sb.Append("[h=" + m.h + "] ");
            Log("Refresh: " + mons.Length + " physical monitors " + sb + "target=" + target);
            return target != IntPtr.Zero;
        }
    }
    static PM[] zeroHolder;

    static PM[] Enumerate()
    {
            var l = new List<PM>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, dc, r, p) =>
            {
                uint n;
                if (GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) && n > 0)
                { var a = new PM[n]; if (GetPhysicalMonitorsFromHMONITOR(m, n, a)) l.AddRange(a); }
                return true;
            }, IntPtr.Zero);
            return l.ToArray();
    }

    public static void Log(string s)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LGMonitorTray.log"), DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine); } catch { }
    }

    public static bool Get(byte code, out int cur, out int max)
    {
        cur = max = 0;
        lock (Lock)
        {
            if (target == IntPtr.Zero) return false;
            for (int i = 0; i < 3; i++)
            {
                uint t, c, x;
                if (GetVCPFeatureAndVCPFeatureReply(target, code, out t, out c, out x)) { cur = (int)c; max = (int)x; return true; }
                Thread.Sleep(40);
            }
            return false;
        }
    }

    public static bool Set(byte code, int v)
    {
        lock (Lock)
        {
            if (target == IntPtr.Zero) return false;
            for (int i = 0; i < 3; i++) { if (SetVCPFeature(target, code, (uint)v)) return true; Thread.Sleep(40); }
            return false;
        }
    }
}

static class Theme
{
    public static readonly Color LgRed = Color.FromArgb(0xA5, 0x00, 0x34);
    public static readonly Color LgRedLight = Color.FromArgb(0xE0, 0x2A, 0x5A);
    public static readonly Color Back = Color.FromArgb(0x2A, 0x1E, 0x22);      // dark with red tint
    public static readonly Color Tile = Color.FromArgb(0x3A, 0x2A, 0x30);
    public static readonly Color TileOn = Color.FromArgb(0xA5, 0x00, 0x34);
    public static readonly Color Track = Color.FromArgb(0x6A, 0x55, 0x5C);
    public static readonly Color Text = Color.FromArgb(0xF2, 0xEC, 0xEE);
    public static readonly Color SubText = Color.FromArgb(0xB8, 0xA8, 0xAD);
    public static readonly Font Label = new Font("Segoe UI", 9f);
    public static readonly Font Value = new Font("Segoe UI Semibold", 9f);
    public static readonly Font Glyph = new Font("Segoe Fluent Icons", 12f);
    public static readonly Font GlyphFallback = new Font("Segoe MDL2 Assets", 12f);
    public static Font Icons { get { return IsInstalled("Segoe Fluent Icons") ? Glyph : GlyphFallback; } }
    static bool IsInstalled(string f) { using (var t = new Font(f, 10f)) return t.Name == f; }
}

// Windows 11-style slider with an icon on the left and the value on the right.
class SliderRow : Control
{
    public string Glyph, Caption;
    public int Max = 100;
    int val;
    bool dragging;
    public event Action<int> ValueChanged;
    public Action IconClick;
    public bool Available = true;

    public SliderRow()
    {
        DoubleBuffered = true; Height = 56; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
    }
    public int Value { get { return val; } set { val = Math.Max(0, Math.Min(Max, value)); Invalidate(); } }

    Rectangle TrackRect { get { return new Rectangle(48, 34, Width - 48 - 52, 4); } }
    Rectangle IconRect { get { return new Rectangle(4, 18, 36, 36); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Back);
        TextRenderer.DrawText(g, Caption, Theme.Label, new Point(46, 4), Theme.SubText);
        TextRenderer.DrawText(g, Glyph, Theme.Icons, IconRect, Available ? Theme.Text : Theme.Track,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        var tr = TrackRect;
        using (var b = new SolidBrush(Theme.Track)) FillRound(g, b, tr, 2);
        int x = tr.Left + (Max == 0 ? 0 : (int)((long)tr.Width * val / Max));
        if (Available)
        {
            using (var b = new SolidBrush(Theme.LgRedLight)) FillRound(g, b, new Rectangle(tr.Left, tr.Top, Math.Max(4, x - tr.Left), tr.Height), 2);
            using (var b = new SolidBrush(Color.FromArgb(0x45, 0x45, 0x45))) g.FillEllipse(b, x - 10, tr.Top - 8, 20, 20);
            using (var b = new SolidBrush(Theme.LgRedLight)) g.FillEllipse(b, x - (dragging ? 7 : 5), tr.Top + 2 - (dragging ? 7 : 5), dragging ? 14 : 10, dragging ? 14 : 10);
        }
        TextRenderer.DrawText(g, Available ? val.ToString() : "--", Theme.Value, new Rectangle(Width - 46, 22, 44, 28), Theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    static void FillRound(Graphics g, Brush b, Rectangle r, int rad)
    {
        using (var p = new GraphicsPath())
        {
            int d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); g.FillPath(b, p);
        }
    }
    void SetFromX(int x)
    {
        var tr = TrackRect;
        int v = (int)Math.Round((double)(x - tr.Left) * Max / Math.Max(1, tr.Width));
        v = Math.Max(0, Math.Min(Max, v));
        if (v != val) { val = v; Invalidate(); if (ValueChanged != null) ValueChanged(v); }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (!Available) return;
        if (IconRect.Contains(e.Location)) { if (IconClick != null) IconClick(); return; }
        if (e.X >= TrackRect.Left - 10 && e.X <= TrackRect.Right + 10) { dragging = true; SetFromX(e.X); Capture = true; }
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SetFromX(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { if (dragging) { dragging = false; Capture = false; Invalidate(); } }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!Available) return;
        int v = Math.Max(0, Math.Min(Max, val + (e.Delta > 0 ? 2 : -2)));
        if (v != val) { val = v; Invalidate(); if (ValueChanged != null) ValueChanged(v); }
    }
}

// Quick-settings style toggle tile.
class Tile : Control
{
    public string Glyph, Caption;
    bool on, hover;
    public event Action Clicked;
    public Tile() { DoubleBuffered = true; Size = new Size(104, 84); Cursor = Cursors.Hand; }
    public bool On { get { return on; } set { on = value; Invalidate(); } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Theme.Back);
        var r = new Rectangle(0, 0, Width - 1, 48);
        Color c = on ? Theme.TileOn : Theme.Tile;
        if (hover) c = ControlPaint.Light(c, 0.15f);
        using (var b = new SolidBrush(c)) using (var p = Round(r, 6)) g.FillPath(b, p);
        TextRenderer.DrawText(g, Glyph, Theme.Icons, r, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, Caption, Theme.Label, new Rectangle(0, 52, Width, 30), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top);
    }
    static GraphicsPath Round(Rectangle r, int rad)
    {
        var p = new GraphicsPath(); int d = rad * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e) { if (Clicked != null) Clicked(); }
}

class Flyout : Form
{
    const byte VCP_BRIGHT = 0x10, VCP_CONTRAST = 0x12, VCP_VOLUME = 0x62, VCP_MUTE = 0x8D, VCP_SHARP = 0x87;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    SliderRow bright, contrast, volume, sharp;
    Tile muteTile, nightTile, startupTile;
    Label status;
    int savedBrightness = -1;
    readonly Dictionary<byte, int> pending = new Dictionary<byte, int>();
    readonly AutoResetEvent wake = new AutoResetEvent(false);

    Panel mainView, settingsView;
    const int W = 360;

    public Flyout()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; BackColor = Theme.Back; KeyPreview = true;

        // ---- main view: brightness + volume ----
        mainView = new Panel { Left = 0, Top = 0, Width = W, Height = 136, BackColor = Theme.Back };
        bright = AddSlider(mainView, "\uE706", "Brightness", 12, VCP_BRIGHT);
        volume = AddSlider(mainView, "\uE767", "Volume", 72, VCP_VOLUME);
        volume.IconClick = ToggleMute;

        // ---- settings view ----
        settingsView = new Panel { Left = 0, Top = 0, Width = W, Height = 272, BackColor = Theme.Back, Visible = false };
        var back = new Label { Left = 12, Top = 10, Width = 30, Height = 28, Text = "\uE72B", Font = Theme.Icons, ForeColor = Theme.Text, BackColor = Theme.Back, Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleCenter };
        back.Click += (s, e) => ShowView(false);
        settingsView.Controls.Add(back);
        settingsView.Controls.Add(new Label { Left = 46, Top = 14, Width = 200, Height = 22, Text = "Settings", Font = Theme.Value, ForeColor = Theme.Text, BackColor = Theme.Back });
        muteTile = AddTile(settingsView, "\uE74F", "Mute", 16, 52);
        nightTile = AddTile(settingsView, "\uE708", "Dim (10%)", 128, 52);
        startupTile = AddTile(settingsView, "\uE7E8", "Start with\nWindows", 240, 52);
        contrast = AddSlider(settingsView, "\uE793", "Contrast", 150, VCP_CONTRAST);
        sharp = AddSlider(settingsView, "\uE71E", "Sharpness", 206, VCP_SHARP);

        Controls.Add(mainView); Controls.Add(settingsView);

        // ---- footer: status, settings, refresh ----
        footer = new Panel { Left = 0, Width = W, Height = 48, BackColor = Color.FromArgb(0x22, 0x18, 0x1B) };
        Controls.Add(footer);
        status = new Label { Left = 16, Top = 15, Width = 230, Height = 20, ForeColor = Theme.SubText, Font = Theme.Label, BackColor = footer.BackColor, Text = "Monitor" };
        footer.Controls.Add(status);
        var gear = new Label { Left = 278, Top = 10, Width = 30, Height = 28, Text = "\uE713", Font = Theme.Icons, ForeColor = Theme.Text, BackColor = footer.BackColor, Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleCenter };
        gear.Click += (s, e) => ShowView(!settingsView.Visible);
        footer.Controls.Add(gear);
        var refresh = new Label { Left = 316, Top = 10, Width = 30, Height = 28, Text = "\uE72C", Font = Theme.Icons, ForeColor = Theme.Text, BackColor = footer.BackColor, Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleCenter };
        refresh.Click += (s, e) => LoadValues(true);
        footer.Controls.Add(refresh);

        nightTile.Clicked += ToggleDim;
        muteTile.Clicked += ToggleMute;
        startupTile.Clicked += () => { bool on = !IsStartup(); SetStartup(on); SetStartupDisabledFlag(!on); startupTile.On = IsStartup(); };
        startupTile.On = IsStartup();

        ShowView(false);
        Deactivate += (s, e) => Hide();
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Hide(); };

        var worker = new Thread(WriteLoop) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }
    Panel footer;

    public static void RenderPreview(string dir)
    {
        var f = new Flyout();
        var vals = new Dictionary<byte, int[]>();
        if (Ddc.Refresh())
            foreach (byte c in new byte[] { VCP_BRIGHT, VCP_CONTRAST, VCP_VOLUME, VCP_SHARP, VCP_MUTE })
            { int cur, max; if (Ddc.Get(c, out cur, out max)) vals[c] = new[] { cur, max }; }
        f.haveMonitor = vals.Count > 0;
        f.Left = -20000; f.Top = -20000; f.Show(); Application.DoEvents();
        f.Apply(vals);
        foreach (var settings in new[] { false, true })
        {
            f.ShowView(settings); Application.DoEvents();
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(System.IO.Path.Combine(dir, settings ? "settings_view.png" : "main_view.png"));
            }
        }
        using (var ic = TrayApp.MakeIconPublic()) using (var bmp = ic.ToBitmap()) bmp.Save(System.IO.Path.Combine(dir, "tray_icon.png"));
    }

    void ShowView(bool settings)
    {
        mainView.Visible = !settings; settingsView.Visible = settings;
        int h = settings ? settingsView.Height : mainView.Height;
        footer.Top = h;
        int bottom = Bottom;
        ClientSize = new Size(W, h + footer.Height);
        if (Visible) Top = bottom - Height;
    }

    Tile AddTile(Control parent, string g, string c, int x, int y)
    {
        var t = new Tile { Glyph = g, Caption = c, Left = x, Top = y };
        parent.Controls.Add(t); return t;
    }

    SliderRow AddSlider(Control parent, string g, string c, int y, byte code)
    {
        var s = new SliderRow { Glyph = g, Caption = c, Left = 12, Top = y, Width = 336 };
        s.ValueChanged += v => Queue(code, v);
        parent.Controls.Add(s); return s;
    }

    // Start with Windows is on by default; it stays off only if the user turned it off.
    const string AppKey = @"Software\LGMonitorTray";
    public static void EnsureDefaultStartup()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
            if (k != null && (k.GetValue("StartupDisabled") as int? ?? 0) == 1) return;
        SetStartup(true);
    }
    static void SetStartupDisabledFlag(bool disabled)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(AppKey)) k.SetValue("StartupDisabled", disabled ? 1 : 0, RegistryValueKind.DWord);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4);        // rounded corners (Win11)
            int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            int border = ColorTranslator.ToWin32(Theme.LgRed); DwmSetWindowAttribute(Handle, 34, ref border, 4); // red border
        }
        catch { }
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; /* WS_EX_TOOLWINDOW */ cp.ClassStyle |= 0x20000; /* drop shadow */ return cp; }
    }

    // Coalesce slider drags so the monitor only gets the latest value.
    void Queue(byte code, int v)
    {
        lock (pending) pending[code] = v;
        wake.Set();
        if (code == VCP_BRIGHT && nightTile.On && v != 10) nightTile.On = false;
    }

    void WriteLoop()
    {
        while (true)
        {
            wake.WaitOne();
            while (true)
            {
                KeyValuePair<byte, int>? item = null;
                lock (pending)
                {
                    foreach (var kv in pending) { item = kv; break; }
                    if (item.HasValue) pending.Remove(item.Value.Key);
                }
                if (!item.HasValue) break;
                bool ok = Ddc.Set(item.Value.Key, item.Value.Value);
                if (!ok) SetStatus("Monitor did not respond");
                Thread.Sleep(60);
            }
        }
    }

    void SetStatus(string s)
    {
        if (IsHandleCreated) BeginInvoke((Action)(() => status.Text = s));
    }

    public void LoadValues(bool rescan)
    {
        SetStatus("Reading monitor...");
        var th = new Thread(() =>
        {
            if (rescan || !haveMonitor)
                for (int i = 0; i < 6; i++) { haveMonitor = Ddc.Refresh(); if (haveMonitor) break; Thread.Sleep(1500); }
            var vals = new Dictionary<byte, int[]>();
            if (haveMonitor)
                foreach (byte c in new byte[] { VCP_BRIGHT, VCP_CONTRAST, VCP_VOLUME, VCP_SHARP, VCP_MUTE })
                {
                    int cur, max;
                    if (Ddc.Get(c, out cur, out max)) vals[c] = new[] { cur, max };
                }
            BeginInvoke((Action)(() => Apply(vals)));
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
    }
    bool haveMonitor;

    void Apply(Dictionary<byte, int[]> vals)
    {
        ApplyOne(bright, vals, VCP_BRIGHT); ApplyOne(contrast, vals, VCP_CONTRAST);
        ApplyOne(volume, vals, VCP_VOLUME); ApplyOne(sharp, vals, VCP_SHARP);
        int[] m;
        bool muted = vals.TryGetValue(VCP_MUTE, out m) && m[0] == 1;
        SetMuteUi(muted);
        status.Text = haveMonitor ? "Monitor  -  connected" : "No DDC/CI monitor found";
    }
    static void ApplyOne(SliderRow s, Dictionary<byte, int[]> vals, byte code)
    {
        int[] v;
        if (vals.TryGetValue(code, out v)) { s.Available = true; s.Max = v[1] > 0 ? v[1] : 100; s.Value = v[0]; }
        else { s.Available = false; s.Invalidate(); }
    }

    void SetMuteUi(bool muted)
    {
        muteTile.On = muted; muteTile.Caption = muted ? "Muted" : "Mute";
        muteTile.Glyph = muted ? "" : ""; muteTile.Invalidate();
        volume.Glyph = muted ? "" : ""; volume.Invalidate();
    }

    void ToggleMute()
    {
        bool mute = !muteTile.On;
        SetMuteUi(mute);
        Queue(VCP_MUTE, mute ? 1 : 2);
    }

    void ToggleDim()
    {
        if (!nightTile.On)
        {
            savedBrightness = bright.Value; nightTile.On = true;
            bright.Value = 10; Queue(VCP_BRIGHT, 10); nightTile.On = true;
        }
        else
        {
            nightTile.On = false;
            int v = savedBrightness >= 0 ? savedBrightness : 50;
            bright.Value = v; Queue(VCP_BRIGHT, v);
        }
    }

    public void Nudge(byte code, int delta)
    {
        SliderRow s = code == VCP_BRIGHT ? bright : volume;
        s.Value = s.Value + delta; Queue(code, s.Value);
    }

    public void ShowNearTray()
    {
        ShowView(false);
        ShowView(false);
        var wa = Screen.PrimaryScreen.WorkingArea;
        Left = wa.Right - Width - 12; Top = wa.Bottom - Height - 12;
        LoadValues(false);
        Show(); Activate();
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool IsStartup()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("LGMonitorTray") != null;
    }
    static void SetStartup(bool on)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (on) k.SetValue("LGMonitorTray", "\"" + Application.ExecutablePath + "\"");
            else k.DeleteValue("LGMonitorTray", false);
        }
    }
}

class TrayApp : ApplicationContext
{
    NotifyIcon icon; Flyout flyout;
    DateTime lastHide = DateTime.MinValue;

    public TrayApp()
    {
        Flyout.EnsureDefaultStartup();
        Flyout.EnsureDefaultStartup();
        flyout = new Flyout();
        flyout.VisibleChanged += (s, e) => { if (!flyout.Visible) lastHide = DateTime.Now; };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (s, e) => flyout.ShowNearTray());
        menu.Items.Add("Exit", null, (s, e) => { icon.Visible = false; Application.Exit(); });
        icon = new NotifyIcon { Icon = MakeIcon(), Text = "DDC Monitor Tray", Visible = true, ContextMenuStrip = menu };
        icon.MouseClick += (s, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            // clicking the icon while open closes it (Deactivate fires first)
            if ((DateTime.Now - lastHide).TotalMilliseconds < 300) return;
            if (flyout.Visible) flyout.Hide(); else flyout.ShowNearTray();
        };
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--show") > 0)
        {
            var t = new System.Windows.Forms.Timer { Interval = 500 };
            t.Tick += (s, e) => { t.Stop(); flyout.ShowNearTray(); };
            t.Start();
        }
    }

    public static Icon MakeIconPublic() { return MakeIcon(); }
    static Icon MakeIcon()
    {
        // Full-bleed design so it reads as large as the system icons.
        const int S = 64;
        var bmp = new Bitmap(S, S);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.Transparent);
            using (var b = new SolidBrush(Theme.LgRedLight))
            using (var p = new GraphicsPath())
            {
                int r = 16, d = r * 2;
                p.AddArc(0, 0, d, d, 180, 90); p.AddArc(S - d, 0, d, d, 270, 90);
                p.AddArc(S - d, S - d, d, d, 0, 90); p.AddArc(0, S - d, d, d, 90, 90);
                p.CloseFigure(); g.FillPath(b, p);
            }
            using (var p = new Pen(Color.White, 6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawRectangle(p, 9, 10, 46, 32);
                g.DrawLine(p, 32, 42, 32, 51);
                g.DrawLine(p, 20, 54, 44, 54);
            }
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, 24, 17, 16, 16);
        }
        using (var big = Icon.FromHandle(bmp.GetHicon()))
            return new Icon(big, SystemInformation.SmallIconSize);
    }
}

static class Program
{
    [STAThread]
    static void Main()
    {
        var argv = Environment.GetCommandLineArgs();
        if (argv.Length > 2 && argv[1] == "--render")   // preview images without showing a window
        {
            Application.EnableVisualStyles();
            Flyout.RenderPreview(argv[2]);
            return;
        }
        bool created;
        using (var m = new Mutex(true, "LGMonitorTray_SingleInstance", out created))
        {
            if (!created) return;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayApp());
        }
    }
}
