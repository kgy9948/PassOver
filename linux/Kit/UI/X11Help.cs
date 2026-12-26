// X11 에 직접 하는 두 가지: 두 번째 실행 때 창을 정말 앞으로(GNOME 은 오래된 시각의 요청을 '준비됐습니다' 알림으로만 바꿈) · '켜는 중' 커서 끝내기.
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls;

namespace NowKit.UI
{
    static class X11Help
    {
        const string X = "libX11.so.6";
        [DllImport(X)] static extern IntPtr XOpenDisplay(IntPtr name); [DllImport(X)] static extern int XCloseDisplay(IntPtr d); [DllImport(X)] static extern nuint XDefaultRootWindow(IntPtr d); [DllImport(X)] static extern nuint XInternAtom(IntPtr d, [MarshalAs(UnmanagedType.LPStr)] string name, int only);
        [DllImport(X)] static extern int XSendEvent(IntPtr d, nuint w, int propagate, nint mask, byte[] ev); [DllImport(X)] static extern nuint XCreateSimpleWindow(IntPtr d, nuint parent, int x, int y, uint w, uint h, uint border, nuint bc, nuint bg); [DllImport(X)] static extern int XSync(IntPtr d, int discard);

        /// <summary>XClientMessageEvent (64비트): type · window · message_type · format · 20바이트</summary>
        static byte[] Message(nuint window, nuint type, int format) { var b = new byte[192]; BitConverter.TryWriteBytes(b.AsSpan(0), 33); BitConverter.TryWriteBytes(b.AsSpan(16), 1); BitConverter.TryWriteBytes(b.AsSpan(32), (ulong)window); BitConverter.TryWriteBytes(b.AsSpan(40), (ulong)type); BitConverter.TryWriteBytes(b.AsSpan(48), format); return b; }
        static void With(Action<IntPtr> act) { if (OperatingSystem.IsWindows() || Shot.On) return; IntPtr d = IntPtr.Zero; try { d = XOpenDisplay(IntPtr.Zero); if (d != IntPtr.Zero) { act(d); XSync(d, 0); } } catch (Exception ex) { Kit.Log("X11: " + ex.Message); } finally { if (d != IntPtr.Zero) XCloseDisplay(d); } }

        [StructLayout(LayoutKind.Sequential)] struct Hints { public nint Flags; public int Input, State; public nuint IconPixmap, IconWindow; public int X, Y; public nuint Mask, Group; }
        [DllImport(X)] static extern int XSetWMHints(IntPtr d, nuint w, ref Hints h);
        /// <summary>처음부터 최소화된 채로 나타나게 (창을 보이기 전에 부름)</summary>
        public static void Iconic(Window w) { if (w?.TryGetPlatformHandle() is { Handle: var h } && h != IntPtr.Zero) With(d => { var x = new Hints { Flags = 3, Input = 1, State = 3 }; XSetWMHints(d, (nuint)h, ref x); }); }

        /// <summary>창을 앞으로. start = 두 번째 실행이 받은 표 (끝의 _TIME숫자 가 사용자가 누른 시각)</summary>
        public static void Front(Window w, string start)
        {
            if (w?.TryGetPlatformHandle() is { Handle: var h } && h != IntPtr.Zero) With(d =>
            {
                var m = Regex.Match(start ?? "", @"_TIME(\d+)"); ulong time = m.Success && ulong.TryParse(m.Groups[1].Value, out var t) ? t : 0; var e = Message((nuint)h, XInternAtom(d, "_NET_ACTIVE_WINDOW", 0), 32);
                BitConverter.TryWriteBytes(e.AsSpan(56), 2L); BitConverter.TryWriteBytes(e.AsSpan(64), time); XSendEvent(d, XDefaultRootWindow(d), 0, 0x180000, e);   // 2 = 사용자가 직접 고른 것
            });
            Done(start);
        }
        /// <summary>데스크톱에 '다 켜졌다' 고 알림 (startup-notification 규격의 remove)</summary>
        public static void Done(string start)
        {
            if (!string.IsNullOrEmpty(start)) With(d =>
            {
                var root = XDefaultRootWindow(d); var me = XCreateSimpleWindow(d, root, -10, -10, 1, 1, 0, 0, 0); var text = Encoding.UTF8.GetBytes("remove: ID=\"" + start.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"\0"); nuint first = XInternAtom(d, "_NET_STARTUP_INFO_BEGIN", 0), rest = XInternAtom(d, "_NET_STARTUP_INFO", 0);
                for (int i = 0; i < text.Length; i += 20) { var e = Message(me, i == 0 ? first : rest, 8); text.AsSpan(i, Math.Min(20, text.Length - i)).CopyTo(e.AsSpan(56)); XSendEvent(d, root, 0, 0x400000, e); }
            });
        }
    }
}
