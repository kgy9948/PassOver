using System.Drawing;
using System.Drawing.Drawing2D;

namespace ShareNow.App;

public sealed class ThemeTile : Control
{
    readonly Pal _p; readonly string _desc; bool _sel, _hover;
    public bool Selected { get => _sel; set { _sel = value; Invalidate(); } }
    public ThemeTile(string name, string desc, Pal p)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Text = name; _desc = desc; _p = p; Size = new Size(220, 176); Cursor = Cursors.Hand; Margin = new Padding(0, 6, 16, 4);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; var cur = Pal.Cur;
        g.Clear(cur.Surface);
        var win = new RectangleF(1, 1, Width - 3, 118);
        using (var path = Pal.Round(win, 10))
        {
            using (var b = new SolidBrush(_p.Window)) g.FillPath(b, path);
            g.SetClip(path);
            using (var b = new SolidBrush(_p.Sidebar)) g.FillRectangle(b, win.X, win.Y, 56, win.Height);
            using (var sel = Pal.Round(new RectangleF(8, 22, 40, 10), 3)) using (var b = new SolidBrush(_p.SidebarSel)) g.FillPath(b, sel);
            using (var b = new SolidBrush(Color.FromArgb(70, _p.SidebarText))) for (int i = 0; i < 3; i++) g.FillRectangle(b, 12, 42 + i * 14, 30, 4);
            var card = new RectangleF(68, 18, win.Width - 80, 86);
            using (var cp = Pal.Round(card, 8))
            {
                using (var b = new SolidBrush(_p.Surface)) g.FillPath(b, cp);
                if (!_p.Dark) using (var pen = new Pen(_p.Border)) g.DrawPath(pen, cp);
            }
            using (var b = new SolidBrush(Color.FromArgb(200, _p.Text))) g.FillRectangle(b, card.X + 10, card.Y + 12, 70, 5);
            using (var b = new SolidBrush(Color.FromArgb(110, _p.SubText))) g.FillRectangle(b, card.X + 10, card.Y + 24, 96, 4);
            using (var b = new SolidBrush(_p.Accent))
            using (var b1 = Pal.Round(new RectangleF(card.X + 10, card.Bottom - 26, 52, 14), 5))
            using (var b2 = Pal.Round(new RectangleF(card.X + 68, card.Bottom - 26, 22, 14), 5)) { g.FillPath(b, b1); g.FillPath(b, b2); }
            g.ResetClip();
            using var pen2 = new Pen(_sel ? cur.Accent : _hover ? cur.SubText : cur.Border, _sel ? 2.5f : 1f);
            g.DrawPath(pen2, path);
        }
        TextRenderer.DrawText(g, Text + (_sel ? "  ✓" : ""), Pal.Bold, new Rectangle(2, 126, Width - 4, 22), _sel ? cur.Accent : cur.Text, TextFormatFlags.Left);
        TextRenderer.DrawText(g, _desc, Pal.Small, new Rectangle(2, 150, Width - 4, 20), cur.SubText, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}
