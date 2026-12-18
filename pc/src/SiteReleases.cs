// 사이트의 releases.json 에서 이 앱의 최신 정식 릴리스 (3시간 이내면 믿음): GitHub API 한도(시간당 60회)에 덜 걸림
using System;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

static class SiteReleases
{
    /// <summary>releases.json 의 이 저장소 첫 정식 릴리스 (GitHub API 의 releases/latest 와 같은 모양). 없거나 오래되면 null</summary>
    public static async Task<JsonNode> Latest(HttpClient http, string name)
    {
        try
        {
            var all = JsonNode.Parse(await http.GetStringAsync("https://kgy9948.github.io/releases.json"));
            long gen = 0;
            try { gen = (long)all?["generated"]; } catch { return null; }
            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - gen > 3 * 3600) return null;
            if (all?["repos"]?[name] is not JsonArray list) return null;
            foreach (var r in list)
            {
                bool pre = false;
                try { pre = (bool?)r?["prerelease"] ?? false; } catch { }
                if (r != null && !pre) return r;
            }
        }
        catch { }
        return null;
    }
}
