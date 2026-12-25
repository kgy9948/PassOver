using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>받을 자리 규칙: 종류 · 보낸 기기 · 이름에 든 말이 맞으면 정한 폴더에 정한 이름으로 저장. 위에서부터 처음 맞는 것 하나만 씀</summary>
public sealed class SaveRule
{
    public string Kind = "any";        // any · image · video · audio · doc · zip · app
    public string From = "", FromName = "";   // 짝지은 기기 아이디 (비면 모든 기기)
    public string Has = "";            // 이름에 든 말 (비면 상관없음)
    public string Dir = "";            // 저장할 폴더 (비면 원래 저장 폴더)
    public string Pattern = "";        // 이름 틀. "/" 앞은 하위 폴더. 비면 원래 이름
    public bool On = true;

    public static readonly string[] Kinds = { "any", "image", "video", "audio", "doc", "zip", "app" };
    static readonly Dictionary<string, string> Ext = new()
    {
        ["image"] = "jpg jpeg png gif webp heic heif bmp tif tiff svg avif dng raw cr2 nef arw",
        ["video"] = "mp4 mov mkv webm avi m4v wmv 3gp ts flv mpg mpeg",
        ["audio"] = "mp3 m4a aac flac wav ogg opus wma aif aiff mid",
        ["doc"] = "pdf txt md doc docx xls xlsx ppt pptx hwp hwpx odt ods odp rtf csv epub",
        ["zip"] = "zip 7z rar gz tar tgz xz zst bz2 iso",
        ["app"] = "exe msi msix apk apks appimage deb rpm dmg pkg",
    };
    public static string KindOf(string name)
    {
        string e = Path.GetExtension(name ?? "").TrimStart('.').ToLowerInvariant();
        return e.Length == 0 ? "" : Ext.FirstOrDefault(x => x.Value.Split(' ').Contains(e)).Key ?? "";
    }

    /// <summary>folder: 폴더째 온 파일인지. 폴더 묶음은 흩어지지 않게, 종류 · 이름을 따지지 않는 규칙만 맞음</summary>
    public bool Matches(string fromId, string name, bool folder)
    {
        if (!On) return false;
        if (From.Length > 0 && From != fromId) return false;
        if (folder) return Kind == "any" && Has.Length == 0;
        if (Kind != "any" && KindOf(name) != Kind) return false;
        return Has.Length == 0 || (name ?? "").Contains(Has, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>이름 틀을 채움 → (하위 폴더, 파일 이름). 칸마다 안전한 이름으로 바꾸고 확장자는 늘 그대로</summary>
    public static (string sub, string name) Fill(string pattern, string name, string from, DateTime t)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return ("", name);
        string ext = Path.GetExtension(name), stem = name[..(name.Length - ext.Length)];
        if (stem.Length == 0) { stem = name; ext = ""; }
        string p = pattern;
        foreach (var (keys, val) in new (string[], string)[]
        {
            (new[] { "이름", "name" }, stem), (new[] { "날짜", "date" }, t.ToString("yyyy-MM-dd")), (new[] { "시간", "time" }, t.ToString("HHmmss")),
            (new[] { "기기", "from" }, Net.SafeName(from ?? "device")), (new[] { "년", "year" }, t.ToString("yyyy")), (new[] { "월", "month" }, t.ToString("MM")), (new[] { "일", "day" }, t.ToString("dd")),
        })
            foreach (var k in keys) p = p.Replace("{" + k + "}", val.Replace('{', '\u0001'), StringComparison.OrdinalIgnoreCase);
        p = p.Replace('\u0001', '{').Replace('\\', '/');
        if (p.TrimEnd().EndsWith('/')) p += stem;
        if (ext.Length > 0 && !p.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) p += ext;
        return (Net.SafeRelDir(p), Net.SafeName(p));
    }

    public JsonObject ToJson() => new() { ["kind"] = Kind, ["from"] = From, ["fromName"] = FromName, ["has"] = Has, ["dir"] = Dir, ["name"] = Pattern, ["on"] = On };
    public static SaveRule FromJson(JsonObject o) => new()
    {
        Kind = Kinds.Contains((string)o["kind"]) ? (string)o["kind"] : "any", From = (string)o["from"] ?? "", FromName = (string)o["fromName"] ?? "",
        Has = (string)o["has"] ?? "", Dir = (string)o["dir"] ?? "", Pattern = (string)o["name"] ?? "", On = (bool?)o["on"] ?? true
    };
}
