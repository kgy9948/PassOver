// 작은 조각: QR 그림 · 클립보드가 바뀐 것 알기
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using NowKit;
using QRCoder;

namespace ShareNow.Linux;

/// <summary>이미 고른 언어의 글 · 사용자가 지은 이름: 표에서 찾지 않고 그대로 (킷의 L 은 이름 속의 낱말까지 옮김)</summary>
static class Raw
{
    static TextBlock Put(TextBlock t, string s) { t.Text = s; return t; }
    public static TextBlock Text(string s, bool sub = false) => Put(NowKit.UI.L.Text("", sub), s); public static TextBlock Bold(string s) => Put(NowKit.UI.L.Bold(""), s); public static TextBlock Color_(string s, IBrush c, bool bold = false) => Put(NowKit.UI.L.Color_("", c, bold), s);
}

/// <summary>QR (어두운 테마에서도 흰 바탕에 검정: 카메라가 읽게)</summary>
sealed class QrView : Control
{
    readonly List<System.Collections.BitArray> _m;
    public QrView(string text, double size) { Width = Height = size; HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left; using var g = new QRCodeGenerator(); _m = g.CreateQrCode(text, QRCodeGenerator.ECCLevel.M).ModuleMatrix; }
    public override void Render(DrawingContext c)
    {
        c.DrawRectangle(Brushes.White, null, new Rect(Bounds.Size), 10, 10); int n = _m.Count; double s = Math.Floor(Bounds.Width / n * 4) / 4, o = (Bounds.Width - s * n) / 2;
        using (c.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased })) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (_m[y][x]) { int w = 1; while (x + w < n && _m[y][x + w]) w++; c.FillRectangle(Brushes.Black, new Rect(o + x * s, o + y * s, s * w, s)); x += w - 1; }
    }
}

/// <summary>클립보드의 주인이 바뀌면 알림 (XFixes). 되풀이해 묻지 않음. Wayland 에서는 데스크톱이 XWayland 에 넘겨줄 때만 (GNOME 은 이 창이 앞에 있을 때)</summary>
sealed unsafe class ClipWatch : IDisposable
{
    [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(IntPtr n); [DllImport("libX11.so.6")] static extern IntPtr XDefaultRootWindow(IntPtr d); [DllImport("libX11.so.6")] static extern IntPtr XInternAtom(IntPtr d, [MarshalAs(UnmanagedType.LPUTF8Str)] string n, bool only);
    [DllImport("libX11.so.6")] static extern int XNextEvent(IntPtr d, byte* e); [DllImport("libX11.so.6")] static extern int XPending(IntPtr d); [DllImport("libX11.so.6")] static extern int XConnectionNumber(IntPtr d); [DllImport("libX11.so.6")] static extern int XCloseDisplay(IntPtr d);
    [DllImport("libXfixes.so.3")] static extern bool XFixesQueryExtension(IntPtr d, out int ev, out int err); [DllImport("libXfixes.so.3")] static extern void XFixesSelectSelectionInput(IntPtr d, IntPtr w, IntPtr sel, ulong mask);
    [StructLayout(LayoutKind.Sequential)] struct PollFd { public int Fd; public short Events, Got; } [DllImport("libc", EntryPoint = "poll")] static extern int Poll(PollFd* f, ulong n, int ms);
    volatile bool _stop; public bool Works { get; private set; }
    public ClipWatch(Action changed)
    {
        var go = new ManualResetEventSlim(); new Thread(() =>
        {
            IntPtr d = IntPtr.Zero;
            try
            {
                d = XOpenDisplay(IntPtr.Zero); if (d == IntPtr.Zero || !XFixesQueryExtension(d, out int ev, out _)) { go.Set(); return; }
                XFixesSelectSelectionInput(d, XDefaultRootWindow(d), XInternAtom(d, "CLIPBOARD", false), 1); XPending(d); Works = true; go.Set(); byte* e = stackalloc byte[256];
                while (!_stop) { while (XPending(d) > 0) { XNextEvent(d, e); if (*(int*)e == ev) changed(); } var p = new PollFd { Fd = XConnectionNumber(d), Events = 1 }; Poll(&p, 1, 60_000); }
            }
            catch (DllNotFoundException) { go.Set(); } catch (Exception x) { Kit.Log("클립보드 살피기: " + x.Message); go.Set(); }
            finally { if (d != IntPtr.Zero) XCloseDisplay(d); }
        }) { IsBackground = true, Name = "clipboard" }.Start(); go.Wait(2000);
    }
    public void Dispose() => _stop = true;
}
