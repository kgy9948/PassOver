using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>설정 (Windows: %APPDATA%\ShareNow, Linux · macOS: ~/.config/sharenow)</summary>
public sealed class Settings
{
    /// <summary>빌드 버전 (ShareNow.Core.csproj 의 Version)</summary>
    public static readonly string Version = typeof(Settings).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    public const int DefaultPort = 47290;
    public string Id = Guid.NewGuid().ToString("N")[..12];
    public string Name = Environment.MachineName;
    /// <summary>앱을 켤 때 부팅 애니메이션을 보지 않음 (PC 창)</summary>
    public bool NoBootAnim;
    public int Port = DefaultPort;
    public string SaveDir = DefaultSaveDir();
    /// <summary>모르는 기기 · 브라우저에서 오는 파일도 묻지 않고 받기</summary>
    public bool AutoAccept;
    /// <summary>믿는 기기 (PIN 으로 짝지음): 묻지 않고 받음 · 클립보드 동기화 상대</summary>
    public List<TrustedPeer> Trusted = new();
    /// <summary>직접 넣은 주소 (Tailscale IP · MagicDNS 이름 · 다른 망)</summary>
    public List<string> ManualPeers = new();
    public bool ClipSync;
    /// <summary>기기마다 알려 준 주소들 (같은 Wi-Fi · Tailscale · VPN · UPnP 바깥 주소). 같은 Wi-Fi 가 아니어도 이 주소로 찾음</summary>
    public Dictionary<string, List<string>> PeerAddrs = new();
    /// <summary>UPnP: 공유기에 받기 포트를 자동으로 열기 (기본 꺼짐). UpnpPort = 지금 열어 둔 바깥 포트 (제거할 때 닫기용)</summary>
    public bool Upnp; public int UpnpPort;
    /// <summary>처음 설정을 마쳤거나 건너뜀 (PC 앱이 처음 창을 열 때 묻는 데 씀)</summary>
    public bool SetupDone;
    /// <summary>받을 때마다 저장 위치를 물음 (짝지은 기기 · '모두 받기' 도 묻는 창을 띄움)</summary>
    public bool AskSaveDir;
    /// <summary>보낸 기기 이름 폴더에 나눠 받기 (옛 실험실 lab.senderFolders 와 같은 값)</summary>
    public bool SenderFolders { get => Lab("lab.senderFolders"); set => SetLab("lab.senderFolders", value); }
    /// <summary>받을 자리 규칙 (위에서부터 처음 맞는 것)</summary>
    public List<SaveRule> Rules = new();
    /// <summary>보낸 기기가 아직 열지 않은 파일을 하루 안에 거둘 수 있게 함</summary>
    public bool AllowRecall = true;
    /// <summary>짝지은 기기에만 보이기: 모르는 기기의 목록에 나오지 않고, 그쪽에서 오는 것은 묻지도 않고 거절</summary>
    public bool Hidden;
    /// <summary>다른 내 기기가 맡긴 파일을 들고 있다가, 받을 기기가 켜지면 전해 줌</summary>
    public bool Keep;
    /// <summary>보낼 때 상대에게 이미 똑같이 있는 파일은 뺌 (짝지은 기기)</summary>
    public bool SkipSame;
    static readonly object TrustGate = new();
    /// <summary>짝 목록을 고침 (목록을 새로 만들어 끼움: 다른 스레드가 읽는 중이어도 됨)</summary>
    public void Trust(Func<List<TrustedPeer>, IEnumerable<TrustedPeer>> f) { lock (TrustGate) Trusted = f(Trusted).ToList(); Save(); }
    /// <summary>짝지을 때 상대가 이 기기 자신의 주소였음: 다른 기기가 아니라 이 PC 안의 웹 페이지 · 프로그램이 짝지은 것</summary>
    public static bool PairedFromHere(TrustedPeer t)
    {
        if (string.IsNullOrEmpty(t.Addr) || !Uri.TryCreate(Net.ToBaseUrl(t.Addr), UriKind.Absolute, out var u) || !System.Net.IPAddress.TryParse(u.Host.Trim('[', ']'), out var ip)) return false;
        return System.Net.IPAddress.IsLoopback(ip) || Net.LocalAddresses().Contains(ip);
    }
    /// <summary>1.11.2 보안 고침 뒤 짝지은 기기 목록을 한 번 살펴봄 (짝지은 기기가 없으면 볼 것도 없음)</summary>
    public bool PairsLooked;
    public string GistToken = "";
    public string Theme = "auto";
    public string Lang = "auto";
    /// <summary>업데이트한 뒤 다시 켜기 (PC 앱)</summary>
    public bool Relaunch = true;
    /// <summary>실험실 (Labs): "lab.이름" → 켬. 모두 기본 꺼짐</summary>
    public Dictionary<string, bool> Labs = new();
    public bool Lab(string key) => Labs.TryGetValue(key, out var v) && v;
    public void SetLab(string key, bool on) { if (on) Labs[key] = true; else Labs.Remove(key); Save(); }

    /// <summary>설정 폴더: SHARENOW_HOME › 포터블(exe 옆 portable.txt → exe 옆 data) › %APPDATA%\ShareNow · ~/.config/sharenow</summary>
    public static string Dir => Environment.GetEnvironmentVariable("SHARENOW_HOME") is { Length: > 0 } h ? h
        : File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.txt")) ? Path.Combine(AppContext.BaseDirectory, "data")
        : _dir ??= FindDir();
    static string _dir;
    /// <summary>이름이 바뀌기 전(ShareNow) 설정을 이어받음. Windows 는 새 폴더로 옮기고, Linux · macOS 는 쓰던 폴더가 있으면 그대로 씀</summary>
    static string FindDir()
    {
        if (OperatingSystem.IsWindows()) { string a = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); return NowKit.TakeOver.Folder(Path.Combine(a, "ShareNow"), Path.Combine(a, "PassOver")); }
        string c = Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(Home, ".config"), "passover"), old = Path.Combine(Path.GetDirectoryName(c), "sharenow");
        return !Directory.Exists(c) && Directory.Exists(old) ? old : c;
    }
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string FilePath => Path.Combine(Dir, "settings.json");

    public static string DefaultSaveDir()
    {
        string dl = Path.Combine(Home, "Downloads");
        if (!OperatingSystem.IsWindows())
        {
            // xdg-user-dirs (한글 리눅스는 '다운로드')
            try
            {
                string f = Path.Combine(Home, ".config", "user-dirs.dirs");
                if (File.Exists(f))
                    foreach (var l in File.ReadAllLines(f))
                        if (l.StartsWith("XDG_DOWNLOAD_DIR="))
                            dl = l[17..].Trim('"').Replace("$HOME", Home);
            }
            catch { }
        }
        string old = Path.Combine(dl, "ShareNow");
        return Directory.Exists(old) && !Directory.Exists(Path.Combine(dl, "PassOver")) ? old : Path.Combine(dl, "PassOver");
    }

    public static Settings Load()
    {
        var s = new Settings();
        // 짝의 열쇠 · 기록이 든 폴더: 같은 컴퓨터의 다른 사용자는 들여다보지 못하게
        if (!OperatingSystem.IsWindows() && Dir == _dir) try { Directory.CreateDirectory(_dir); File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        try
        {
            if (JsonFile.Read(FilePath) is JsonObject o)
            {
                s.Id = (string)o["id"] ?? s.Id;
                s.Name = (string)o["name"] ?? s.Name;
                s.Port = (int?)o["port"] ?? s.Port;
                s.SaveDir = (string)o["saveDir"] ?? s.SaveDir;
                s.AutoAccept = (bool?)o["autoAccept"] ?? false; s.NoBootAnim = (bool?)o["noBootAnim"] ?? false;
                s.Trusted = (o["trusted"] as JsonArray)?.OfType<JsonObject>().Select(x => new TrustedPeer((string)x["id"], (string)x["name"], (string)x["key"], (string)x["addr"]) { Proves = (bool?)x["proves"] == true, Locks = (bool?)x["locks"] == true, Fresh = (bool?)x["fresh"] == true })
                    .Where(x => x.Id != null && x.Key != null).ToList() ?? new();
                s.ManualPeers = (o["manualPeers"] as JsonArray)?.Select(x => (string)x).Where(x => x != null).ToList() ?? new();
                s.ClipSync = (bool?)o["clipSync"] ?? false;
                if (o["peerAddrs"] is JsonObject pa) foreach (var kv in pa) if (kv.Value is JsonArray a) s.PeerAddrs[kv.Key] = a.Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x)).ToList();
                s.Upnp = (bool?)o["upnp"] ?? false; s.UpnpPort = (int?)o["upnpPort"] ?? 0; s.SetupDone = (bool?)o["setupDone"] ?? false; s.AskSaveDir = (bool?)o["askSaveDir"] ?? false;
                s.Hidden = (bool?)o["hidden"] ?? false; s.Keep = (bool?)o["keep"] ?? false; s.SkipSame = (bool?)o["skipSame"] ?? false;
                s.AllowRecall = (bool?)o["allowRecall"] ?? true; s.Rules = (o["rules"] as JsonArray)?.OfType<JsonObject>().Select(SaveRule.FromJson).ToList() ?? new();
                s.PairsLooked = (bool?)o["pairsLooked"] ?? s.Trusted.Count == 0;
                s.GistToken = Secret.Unprotect((string)o["gistToken"] ?? "");
                s.Theme = (string)o["theme"] ?? "auto";
                s.Lang = (string)o["lang"] ?? "auto"; s.Relaunch = (bool?)o["update.relaunch"] ?? true;
                if (o["labs"] is JsonObject lo) foreach (var kv in lo) if (kv.Key.StartsWith("lab.") && kv.Value is JsonValue jv && jv.TryGetValue<bool>(out var b) && b) s.Labs[kv.Key] = true;
                return s;
            }
        }
        catch { }
        s.PairsLooked = true; s.Save();
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var o = new JsonObject
            {
                ["id"] = Id, ["name"] = Name, ["port"] = Port, ["saveDir"] = SaveDir, ["autoAccept"] = AutoAccept, ["noBootAnim"] = NoBootAnim,
                ["trusted"] = new JsonArray(Trusted.Select(x => (JsonNode)new JsonObject { ["id"] = x.Id, ["name"] = x.Name, ["key"] = x.Key, ["addr"] = x.Addr, ["proves"] = x.Proves, ["locks"] = x.Locks, ["fresh"] = x.Fresh }).ToArray()),
                ["manualPeers"] = new JsonArray(ManualPeers.Select(x => (JsonNode)x).ToArray()),
                ["clipSync"] = ClipSync, ["update.relaunch"] = Relaunch, ["upnp"] = Upnp, ["upnpPort"] = UpnpPort, ["setupDone"] = SetupDone, ["askSaveDir"] = AskSaveDir, ["allowRecall"] = AllowRecall, ["hidden"] = Hidden, ["keep"] = Keep, ["skipSame"] = SkipSame, ["pairsLooked"] = PairsLooked, ["rules"] = new JsonArray(Rules.Select(x => (JsonNode)x.ToJson()).ToArray()),
                ["peerAddrs"] = new JsonObject(PeerAddrs.Select(x => KeyValuePair.Create(x.Key, (JsonNode)new JsonArray(x.Value.Select(v => (JsonNode)v).ToArray())))), ["gistToken"] = Secret.Protect(GistToken), ["theme"] = Theme, ["lang"] = Lang,
                ["labs"] = new JsonObject(Labs.Where(x => x.Value).Select(x => KeyValuePair.Create(x.Key, (JsonNode)true)))
            };
            JsonFile.Write(FilePath, o, true);
        }
        catch { }
    }
}

/// <summary>Proves: 열쇠로 자기를 증명한 적이 있는 기기 (1.11.0~). 다음부터는 증명 없이는 보내지 않음.
/// Locks: 잠긴 길로 주고받은 적이 있음 (1.12.0~). 다음부터는 잠그지 않고는 보내지 않음 · Fresh: 짝 열쇠가 망을 지나간 적 없음 (1.12.0 이상끼리 짝지음)</summary>
public sealed record TrustedPeer(string Id, string Name, string Key, string Addr) { public bool Proves { get; init; } public bool Locks { get; init; } public bool Fresh { get; init; } }

/// <summary>토큰 보관: Windows 는 DPAPI(현재 사용자), 그 밖은 파일 권한 600 에 맡김</summary>
static class Secret
{
    public static string Protect(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (OperatingSystem.IsWindows())
            try { return "dpapi:" + Convert.ToBase64String(Dpapi.Protect(System.Text.Encoding.UTF8.GetBytes(s))); } catch { }
        return s;
    }
    public static string Unprotect(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.StartsWith("dpapi:") && OperatingSystem.IsWindows())
            try { return System.Text.Encoding.UTF8.GetString(Dpapi.Unprotect(Convert.FromBase64String(s[6..]))); } catch { return ""; }
        return s;
    }
}

static class Dpapi
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct Blob { public int Len; public IntPtr Data; }
    [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptProtectData(ref Blob i, string d, IntPtr e, IntPtr r, IntPtr p, int f, ref Blob o);
    [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(ref Blob i, IntPtr d, IntPtr e, IntPtr r, IntPtr p, int f, ref Blob o);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    static byte[] Run(byte[] data, bool protect)
    {
        var h = System.Runtime.InteropServices.GCHandle.Alloc(data, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            var i = new Blob { Len = data.Length, Data = h.AddrOfPinnedObject() }; var o = new Blob();
            bool ok = protect ? CryptProtectData(ref i, "PassOver", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref o)
                              : CryptUnprotectData(ref i, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref o);
            if (!ok) throw new InvalidOperationException("DPAPI");
            var r = new byte[o.Len]; System.Runtime.InteropServices.Marshal.Copy(o.Data, r, 0, o.Len); LocalFree(o.Data); return r;
        }
        finally { h.Free(); }
    }
    public static byte[] Protect(byte[] d) => Run(d, true);
    public static byte[] Unprotect(byte[] d) => Run(d, false);
}
