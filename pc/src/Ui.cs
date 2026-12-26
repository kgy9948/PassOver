// Now 앱(ReNow · DeckNow)과 같은 외형: 심플 라이트 · 심플 다크 팔레트(DeckNow Theme.cs 와 같은 값), 포인트 색만 ShareNow 파랑.
//   왼쪽 내비게이션 · 둥근 카드 · 아래 상태 줄 · 토글 스위치 · 평면 버튼
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ShareNow.App;

public sealed class Pal
{
    public bool Dark;
    public Color Window, Surface, Surface2, Border, Text, SubText, Accent, AccentHover, AccentText,
        Sidebar, SidebarText, SidebarSel, SidebarSelText, Input, InputBorder, Hover, Pressed, Danger, Good, Warn;

    static Color C(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    public static readonly Pal Light = new()
    {
        Window = C(0xF5F6FA), Surface = C(0xFFFFFF), Surface2 = C(0xF0F1F6), Border = C(0xE3E5EC),
        Text = C(0x15171C), SubText = C(0x6A6F7E), Accent = C(0x3647C9), AccentHover = C(0x4F5FD6), AccentText = Color.White,
        Sidebar = C(0xFFFFFF), SidebarText = C(0x4B5060), SidebarSel = C(0xEBEDFA), SidebarSelText = C(0x2F3EB0),
        Input = C(0xFFFFFF), InputBorder = C(0xDADDE6), Hover = C(0xF0F1F6), Pressed = C(0xE6E8EF),
        Danger = C(0xDC3545), Good = C(0x2EA043), Warn = C(0xD68C00),
    };
    public static readonly Pal DarkPal = new()
    {
        Dark = true,
        Window = C(0x111215), Surface = C(0x1B1C21), Surface2 = C(0x24262D), Border = C(0x2E3038),
        Text = C(0xECECF1), SubText = C(0x9A9CAA), Accent = C(0x8691DF), AccentHover = C(0x9BA4E6), AccentText = C(0x101114),
        Sidebar = C(0x0C0D10), SidebarText = C(0xA9ABB8), SidebarSel = C(0x1F2027), SidebarSelText = C(0xFFFFFF),
        Input = C(0x24262D), InputBorder = C(0x363945), Hover = C(0x2A2C34), Pressed = C(0x32343D),
        Danger = C(0xFF5D6C), Good = C(0x46D17E), Warn = C(0xFFC14D),
    };

    /// <summary>지금 팔레트 (Program 이 창을 열기 전에 고름)</summary>
    public static Pal Cur = Light;

    /// <summary>Windows 앱 모드가 어두운지 (HKCU ... Personalize\AppsUseLightTheme = 0)</summary>
    public static bool SystemDark()
    {
        try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0; }
        catch { return false; }
    }

    public static Pal For(string theme) => theme == "dark" || (theme != "light" && SystemDark()) ? DarkPal : Light;

    // ── 글꼴 (DeckNow 심플 테마와 같은 Segoe UI 9.5, 한글은 맑은 고딕으로 이어짐) ──
    static readonly string Family = new InstalledFontCollection().Families.Any(f => f.Name == "Segoe UI") ? "Segoe UI" : "Malgun Gothic";
    public static readonly Font Body = new(Family, 9.5f);
    public static readonly Font Bold = new(Family, 9.5f, FontStyle.Bold);
    public static readonly Font Small = new(Family, 8.75f);
    public static readonly Font CardTitle = new(Family, 11f, FontStyle.Bold);
    public static readonly Font Header = new(Family, 14f, FontStyle.Bold);
    public static readonly Font Huge = new(Family, 22f, FontStyle.Bold);
    static readonly string IconFamily = new InstalledFontCollection().Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    public static readonly Font Icon = new(IconFamily, 11f);

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    /// <summary>제목 표시줄도 다크로 (Windows 10 20H1+)</summary>
    public static void DarkTitle(IntPtr h, bool dark) { int v = dark ? 1 : 0; try { DwmSetWindowAttribute(h, 20, ref v, 4); } catch { } }
}

/// <summary>둥근 카드: 제목(선택) + 위에서 아래로 쌓이는 내용. 너비는 페이지가 정한다</summary>
public sealed class Card : Panel
{
    public readonly FlowLayoutPanel Body = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
    readonly Label _title;

    public Card(string title = null, string sub = null)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(20, 16, 20, 18); Margin = new Padding(0, 0, 0, 14);
        BackColor = Pal.Cur.Window;
        Body.BackColor = Pal.Cur.Surface;
        Controls.Add(Body);
        Body.Location = new Point(Padding.Left, Padding.Top);
        if (title != null) { _title = Ui.Text(title, Pal.CardTitle); _title.Margin = new Padding(0, 0, 0, sub == null ? 8 : 2); Body.Controls.Add(_title); }
        if (sub != null) Body.Controls.Add(Ui.Sub(sub, new Padding(0, 0, 0, 10)));
    }

    /// <summary>카드 너비를 맞추고 안쪽 줄바꿈 폭도 같이</summary>
    public void FitWidth(int w)
    {
        int inner = Math.Max(100, w - Padding.Horizontal);
        Body.MinimumSize = new Size(inner, 0); Body.MaximumSize = new Size(inner, 0);
        foreach (Control c in Body.Controls)
            if (c is Label { AutoSize: true } l) l.MaximumSize = new Size(inner - l.Margin.Horizontal, 0);
            else if (c is Row r) r.FitWidth(inner);
            else if (c is Switch or Radio or Meter or ListBox) c.Width = inner - c.Margin.Horizontal;
        MinimumSize = new Size(w, 0); MaximumSize = new Size(w, 0);
    }

    public T Add<T>(T c) where T : Control { Body.Controls.Add(c); return c; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Pal.Cur.Window);
        using var path = Pal.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 12);
        using (var b = new SolidBrush(Pal.Cur.Surface)) g.FillPath(b, path);
        if (!Pal.Cur.Dark) using (var p = new Pen(Pal.Cur.Border)) g.DrawPath(p, path);
    }
}

/// <summary>가로 한 줄 (버튼 · 입력 나란히). 카드 폭에 맞춰 줄바꿈</summary>
public sealed class Row : FlowLayoutPanel
{
    public Row(params Control[] items)
    {
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = true; Margin = new Padding(0, 2, 0, 4);
        BackColor = Pal.Cur.Surface;
        Controls.AddRange(items);
    }
    public void FitWidth(int w) { MaximumSize = new Size(w, 0); }
}

/// <summary>글 한 덩이 + 오른쪽 버튼들. 글이 남는 폭을 다 쓰고, 버튼 때문에 너무 좁아지면 버튼을 아랫줄로</summary>
public sealed class Entry : Panel
{
    readonly Control _lead; readonly Label _text; readonly List<Control> _acts;
    public Entry(Label text, IEnumerable<Control> acts, Control lead = null)
    {
        _text = text; _acts = acts.ToList(); _lead = lead; BackColor = Pal.Cur.Surface; Margin = new Padding(0, 1, 0, 1); Tag = "fill"; Width = 600;
        _text.Margin = Padding.Empty; if (lead != null) Controls.Add(lead); Controls.Add(_text); Controls.AddRange(_acts.ToArray()); Arrange();
    }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }
    void Arrange()
    {
        if (_acts == null) return;
        int gap = 6, x0 = _lead == null ? 0 : _lead.Width + 6, bw = _acts.Sum(a => a.Width + gap), free = Width - x0 - bw - 6; bool under = _acts.Count > 0 && free < 260; int tw = under ? Width - x0 : free;
        if (_text.MaximumSize.Width != tw) _text.MaximumSize = new Size(Math.Max(60, tw), 0);
        int th = _text.GetPreferredSize(new Size(tw, 0)).Height, bh = _acts.Count == 0 ? 0 : _acts.Max(a => a.Height), h = under ? th + bh + 10 : Math.Max(th + 6, bh + 4);
        _text.Location = new Point(x0, under ? 3 : (h - th) / 2); if (_lead != null) _lead.Location = new Point(0, under ? 3 : (h - _lead.Height) / 2);
        int x = under ? x0 : Width - bw + gap; foreach (var a in _acts) { a.Location = new Point(x, under ? th + 7 : (h - a.Height) / 2); x += a.Width + gap; }
        if (Height != h) Height = h;
    }
}

/// <summary>평면 버튼: primary(초록) · 보통(회색) · danger(빨강). 아이콘 글리프 선택</summary>
public class FlatButton : Button
{
    public enum Kind { Normal, Primary, Danger }
    public Kind Style;
    public string Glyph;
    bool _hover, _down;

    public FlatButton(string text, Kind kind = Kind.Normal, string glyph = null)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Text = text; Style = kind; Glyph = glyph;
        Font = kind == Kind.Normal ? Pal.Body : Pal.Bold;
        Cursor = Cursors.Hand; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Margin = new Padding(0, 4, 8, 4); Padding = new Padding(14, 0, 14, 0);
        BackColor = Pal.Cur.Surface;
        AutoSize = false;
        Size = GetPreferredSize(Size.Empty);
    }

    public override Size GetPreferredSize(Size proposed)
    {
        var t = TextRenderer.MeasureText(Text, Font);
        int w = t.Width + Padding.Horizontal + (Glyph != null ? 24 : 0);
        return new Size(Math.Max(64, w), 34);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Size = GetPreferredSize(Size.Empty); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Pal.Cur; var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? p.Surface);
        Color bg, fg;
        switch (Style)
        {
            case Kind.Primary: bg = _hover ? p.AccentHover : p.Accent; fg = p.AccentText; break;
            case Kind.Danger: bg = p.Danger; fg = Color.White; break;
            default: bg = _down ? p.Pressed : _hover ? p.Hover : p.Surface2; fg = p.Text; break;
        }
        if (Style == Kind.Normal && !p.Dark && !_hover) bg = p.Surface2;
        if (!Enabled) { bg = p.Surface2; fg = p.SubText; }
        using (var path = Pal.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8))
        {
            using (var b = new SolidBrush(bg)) g.FillPath(b, path);
            if (Style == Kind.Normal) using (var pen = new Pen(p.Border)) g.DrawPath(pen, path);
        }
        var r = new Rectangle(0, 0, Width, Height);
        if (Glyph != null)
        {
            var tw = TextRenderer.MeasureText(Text, Font).Width;
            int x = (Width - (tw + 24)) / 2;
            TextRenderer.DrawText(g, Glyph, Pal.Icon, new Rectangle(x, 0, 20, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            r = new Rectangle(x + 24, 0, tw + 2, Height);
            TextRenderer.DrawText(g, Text, Font, r, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
        else TextRenderer.DrawText(g, Text, Font, r, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) using (var pen = new Pen(p.Accent, 1.5f)) g.DrawPath(pen, Pal.Round(new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), 7));
    }
}

/// <summary>토글 스위치 (체크박스 대신, DeckNow 심플 테마와 같은 모양). 제목 + 작은 설명</summary>
public sealed class Switch : CheckBox
{
    public string Desc;
    public Switch(string text, string desc = null)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Text = text; Desc = desc; Font = Pal.Body; Cursor = Cursors.Hand; AutoSize = false;
        Margin = new Padding(0, 4, 0, 4); BackColor = Pal.Cur.Surface;
        Height = desc == null ? 30 : 46; Width = 420;
    }
    /// <summary>설명이 길면 자르지 않고 줄을 늘림</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e); if (Desc == null || Width < 120) return;
        int h = Math.Max(46, 25 + TextRenderer.MeasureText(Desc, Pal.Small, new Size(Width - 52, 0), TextFormatFlags.WordBreak).Height + 5); if (Height != h) Height = h;
    }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Pal.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? p.Surface);
        const int sw = 40, sh = 22;
        int sx = Width - sw - 2, sy = (Height - sh) / 2;
        var track = Checked ? (Enabled ? p.Accent : p.SubText) : p.Dark ? p.Pressed : C2(p);
        using (var path = Pal.Round(new RectangleF(sx, sy, sw, sh), sh / 2f)) using (var b = new SolidBrush(track)) g.FillPath(b, path);
        int kx = Checked ? sx + sw - sh + 3 : sx + 3;
        using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, sy + 3, sh - 6, sh - 6);
        var fg = Enabled ? p.Text : p.SubText;
        if (Desc == null) TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, sx - 10, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.WordEllipsis);
        else
        {
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 3, sx - 10, 22), fg, TextFormatFlags.Top | TextFormatFlags.WordEllipsis);
            TextRenderer.DrawText(g, Desc, Pal.Small, new Rectangle(0, 25, sx - 10, Height - 25), p.SubText, TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }
    }
    static Color C2(Pal p) => Color.FromArgb(0xCF, 0xD2, 0xDC);
}

/// <summary>둥근 라디오 (초록 점)</summary>
public sealed class Radio : RadioButton
{
    public string Desc;
    public Radio(string text, string desc = null)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Text = text; Desc = desc; Font = Pal.Body; Cursor = Cursors.Hand; AutoSize = false;
        Margin = new Padding(0, 3, 0, 3); BackColor = Pal.Cur.Surface; Height = desc == null ? 28 : 46; Width = 420;
    }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Pal.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? p.Surface);
        int cy = Desc == null ? Height / 2 : 14;
        using (var pen = new Pen(Checked ? p.Accent : p.InputBorder, 1.6f)) g.DrawEllipse(pen, 1, cy - 8, 16, 16);
        if (Checked) using (var b = new SolidBrush(p.Accent)) g.FillEllipse(b, 5, cy - 4, 8, 8);
        if (Desc == null) TextRenderer.DrawText(g, Text, Font, new Rectangle(26, 0, Width - 26, Height), p.Text, TextFormatFlags.VerticalCenter);
        else
        {
            TextRenderer.DrawText(g, Text, Pal.Bold, new Rectangle(26, 3, Width - 26, 22), p.Text, TextFormatFlags.Top);
            TextRenderer.DrawText(g, Desc, Pal.Small, new Rectangle(26, 25, Width - 26, Height - 25), p.SubText, TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }
    }
}

/// <summary>사용량 막대 (둥근 트랙, 80% 넘으면 주황 · 90% 넘으면 빨강)</summary>
public sealed class Meter : Control
{
    double _pct;
    public double Pct { get => _pct; set { _pct = value; Invalidate(); } }
    public Meter() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); Height = 8; Margin = new Padding(0, 2, 0, 8); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Pal.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? p.Surface);
        var col = _pct >= 90 ? p.Danger : _pct >= 80 ? p.Warn : p.Accent;
        using (var path = Pal.Round(new RectangleF(0, 0, Width - 1, Height - 1), Height / 2f)) using (var b = new SolidBrush(Color.FromArgb(p.Dark ? 60 : 40, col))) g.FillPath(b, path);
        float w = (float)Math.Clamp(_pct / 100, 0, 1) * (Width - 1);
        if (w > 1) using (var path = Pal.Round(new RectangleF(0, 0, Math.Max(w, Height), Height - 1), Height / 2f)) using (var b = new SolidBrush(col)) g.FillPath(b, path);
    }
}

/// <summary>왼쪽 내비게이션 항목</summary>
public sealed class NavItem : Control
{
    public string Glyph; bool _sel, _hover;
    public bool Selected { get => _sel; set { _sel = value; Invalidate(); } }
    public NavItem(string glyph, string text)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Glyph = glyph; Text = text; Font = Pal.Body; Height = 40; Cursor = Cursors.Hand; Margin = new Padding(0, 0, 0, 4);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Pal.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(p.Sidebar);
        if (_sel || _hover)
            using (var path = Pal.Round(new RectangleF(0, 0, Width - 1, Height - 1), 8)) using (var b = new SolidBrush(_sel ? p.SidebarSel : p.Hover)) g.FillPath(b, path);
        if (_sel && p.Dark) using (var b = new SolidBrush(p.Accent)) g.FillRectangle(b, 0, 10, 3, Height - 20);
        var fg = _sel ? p.SidebarSelText : p.SidebarText;
        TextRenderer.DrawText(g, Glyph, Pal.Icon, new Rectangle(12, 0, 22, Height), _sel ? (p.Dark ? p.Accent : p.SidebarSelText) : fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(g, Text, _sel ? Pal.Bold : Pal.Body, new Rectangle(42, 0, Width - 46, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

public static class Ui
{
    public static Label Text(string t, Font f = null, Color? c = null, Padding? m = null) => new()
    {
        Text = t, AutoSize = true, UseMnemonic = false, Font = f ?? Pal.Body, ForeColor = c ?? Pal.Cur.Text, BackColor = Color.Transparent, Margin = m ?? new Padding(0, 2, 0, 2),
    };
    public static Label Sub(string t, Padding? m = null) => Text(t, Pal.Body, Pal.Cur.SubText, m ?? new Padding(0, 2, 0, 4));

    /// <summary>입력 칸 색을 팔레트에 맞춤</summary>
    public static T Input<T>(T c) where T : Control { c.BackColor = Pal.Cur.Input; c.ForeColor = Pal.Cur.Text; c.Font = Pal.Body; if (c is TextBox or ListBox) DarkScroll(c); if (c is ComboBox b) b.FlatStyle = FlatStyle.Flat; /* 안 그러면 어두운 테마에서도 흰 칸 */ return c; }
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
    /// <summary>어두운 테마에서 굴림 막대도 어둡게</summary>
    public static void DarkScroll(Control c) { if (!Pal.Cur.Dark) return; void Set() { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } } if (c.IsHandleCreated) Set(); c.HandleCreated += (_, _) => Set(); }

    // Segoe Fluent Icons / MDL2 글리프
    public const string GHome = "", GPhone = "", GCode = "", GBell = "", GTheme = "", GInfo = "",
        GSend = "", GSync = "", GCopy = "", GKey = "", GLink = "", GDelete = "", GFolder = "",
        GSwap = "", GDownload = "", GGlobe = "", GCheck = "";
    public const string GShare = "\ue72d", GPaste = "\ue77f", GNote = "\ue70b", GBluetooth = "\ue702", GQr = "\ued14",
        GDevices = "\ue772", GPc = "\ue7f8", GAdd = "\ue710", GOpen = "\ue8a7", GCloud = "\ue753", GLock = "\ue72e", GCancel = "\ue711", GLab = "\ue82f";
}
