// 앱 이름이 바뀐 뒤 처음 켤 때 (리눅스): 옛 이름의 설정 · 기록 폴더, 자동 실행, 앱 메뉴, 명령 링크를 새 이름으로 이어받음.
//   앱은 AppMeta.OldNames = new[] { "옛이름" } 만 적으면 됨. 꾸러미(deb 등)의 이름은 pack.conf 의 REPLACES 가 맡음.
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace NowKit
{
    public static class TakeOver
    {
        static bool Filled(string d) { try { return Directory.Exists(d) && Directory.EnumerateFileSystemEntries(d).Any(); } catch (UnauthorizedAccessException) { return true; } }
        /// <summary>쓸 폴더. 새 폴더가 없고(비었고) 옛 폴더가 있으면 이름을 바꿈 (한 번에 되거나 전혀 안 됨). 못 하면 이번에는 옛 폴더를 그대로 (설정이 사라져 보이지 않게)</summary>
        public static string Folder(string from, string to)
        {
            try { if (Filled(to) || !Filled(from)) return to; if (Directory.Exists(to)) Directory.Delete(to); Directory.Move(from, to); FixPaths(to, from, to); return to; }
            catch (Exception) { return Filled(to) || !Directory.Exists(from) ? to : from; }   // 다른 프로세스가 먼저 옮겼거나, 옮길 수 없는 자리
        }
        /// <summary>맨 위 .json 에 적힌 옛 폴더 경로를 새 폴더로</summary>
        static void FixPaths(string dir, string from, string to)
        {
            foreach (var f in Directory.GetFiles(dir, "*.json")) try { if (new FileInfo(f).Length > 4 << 20) continue; string s = File.ReadAllText(f), t = s.Replace(from + "/", to + "/").Replace(from + "\"", to + "\""); if (t != s) Kit.WritePrivate(f, t); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        /// <summary>창이 뜬 뒤 한 번: 옛 이름의 자동 실행 · 앱 메뉴 · 명령 링크를 새 이름으로. 우리가 만든 것(X-NowApp)만 건드림</summary>
        public static void Entries()
        {
            foreach (var old in Kit.Meta.OldNames.Select(n => n.ToLowerInvariant()).Where(n => n != Kit.Meta.Cmd))
                try
                {
                    string auto = Path.Combine(Kit.ConfigHome, "autostart", old + ".desktop"), menu = DesktopEntry.PathOf(old), link = Path.Combine(Kit.BinHome, old); bool Ours(string f) => File.Exists(f) && File.ReadAllText(f).Contains("X-NowApp=true");
                    if (Ours(auto)) { if (Kit.Meta.CanAutostart && !File.ReadAllText(auto).Contains("Hidden=true") && !Autostart.On) Autostart.Set(true); File.Delete(auto); Kit.Log("자동 실행을 새 이름으로: " + old); }
                    if (Ours(menu)) { DesktopEntry.Remove(old); if (SelfMenu.Useful) SelfMenu.Add(); Kit.Log("앱 메뉴를 새 이름으로: " + old); }
                    if (new FileInfo(link).LinkTarget is { } t && !File.Exists(t)) File.Delete(link);
                }
                catch (Exception ex) { Kit.Log("옛 이름 정리 " + old + ": " + ex.Message); }
        }
    }
}
