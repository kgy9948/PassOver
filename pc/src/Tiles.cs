// 홈 화면 부품: 끌어다 놓는 칸 · 보낼 곳 타일 · QR 그림
using System.Drawing;
using System.Drawing.Drawing2D;
using QRCoder;

namespace ShareNow.App;

/// <summary>파일을 끌어다 놓는 칸 (점선 테두리)</summary>
sealed class DropZone : Control
{
    public string Title = L("여기에 파일 · 폴더를 끌어다 놓으세요", "Drop files or folders here"), Sub = L("또는 눌러서 고르기", "or click to choose");
    bool _over;
    public event Action<string[]> Dropped;
    public DropZone()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AllowDrop = true; Height = 120; Cursor = Cursors.Hand; Margin = new Padding(0, 4, 0, 8);
    }
    protected override void OnDragEnter(DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.Copy; _over = true; Invalidate(); } }
    protected override void OnDragLeave(EventArgs e) { _over = false; Invalidate(); }
    protected override void OnDragDrop(DragEventArgs e) { _over = false; Invalidate(); if (e.Data.GetData(DataFormats.FileDrop) is string[] f) Dropped?.Invoke(f); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Pal.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? p.Surface);
        var r = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var path = Pal.Round(r, 12))
        {
            using (var b = new SolidBrush(_over ? Color.FromArgb(28, p.Accent) : p.Surface2)) g.FillPath(b, path);
            using var pen = new Pen(_over ? p.Accent : p.Border, 2) { DashStyle = DashStyle.Dash };
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Ui.GShare, new Font(Pal.Icon.FontFamily, 20f), new Rectangle(0, 14, Width, 36), _over ? p.Accent : p.SubText, TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(g, Title, Pal.Bold, new Rectangle(0, 56, Width, 24), p.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Sub, Pal.Small, new Rectangle(8, 82, Width - 16, 22), p.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>보낼 곳 하나 (주변 기기 · QR · 웹 · 블루투스). 눌러서 보내거나 파일을 바로 끌어다 놓음</summary>
sealed class TargetTile : Control
{
    public string Glyph, Title, Desc; public bool Badge, Dim;
    bool _hover, _over;
    public event Action<string[]> Dropped;
    public TargetTile(string glyph, string title, string desc, bool badge = false, bool dim = false)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Glyph = glyph; Title = title; Desc = desc; Badge = badge; Dim = dim; Text = title; AccessibleName = title + " · " + desc;
        Size = new Size(200, 84); Margin = new Padding(0, 4, 10, 6); Cursor = Cursors.Hand; AllowDrop = true;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnDragEnter(DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.Copy; _over = true; Invalidate(); } }
    protected override void OnDragLeave(EventArgs e) { _over = false; Invalidate(); }
    protected override void OnDragDrop(DragEventArgs e) { _over = false; Invalidate(); if (e.Data.GetData(DataFormats.FileDrop) is string[] f) Dropped?.Invoke(f); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Pal.Cur; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? p.Surface);
        using (var path = Pal.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 12))
        {
            using (var b = new SolidBrush(_over ? Color.FromArgb(36, p.Accent) : _hover ? p.Hover : p.Surface2)) g.FillPath(b, path);
            using var pen = new Pen(_over || _hover ? p.Accent : p.Border, _over ? 2 : 1); g.DrawPath(pen, path);
        }
        var circle = new Rectangle(14, (Height - 40) / 2, 40, 40);
        using (var b = new SolidBrush(Color.FromArgb(p.Dark ? 60 : 30, Dim ? p.SubText : p.Accent))) g.FillEllipse(b, circle);
        TextRenderer.DrawText(g, Glyph, Pal.Icon, circle, Dim ? p.SubText : p.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, Title, Pal.Bold, new Rectangle(64, 18, Width - 70, 22), Dim ? p.SubText : p.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, Desc, Pal.Small, new Rectangle(64, 42, Width - 70, 20), p.SubText, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Badge) using (var b = new SolidBrush(p.Good)) g.FillEllipse(b, Width - 18, 10, 8, 8);
    }
}

static class Qr
{
    public static Bitmap Make(string text, int px = 6)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(px);
        using var ms = new MemoryStream(png);
        return new Bitmap(ms);
    }
}
