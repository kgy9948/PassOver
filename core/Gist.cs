using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>클라우드 메모: 내 GitHub 의 비밀 Gist 하나("PassOver memos")에 메모를 파일로 보관</summary>
public sealed class Gist
{
    const string Desc = "ShareNow memos";   // 옛 이름 그대로: 이미 만들어 둔 메모장(Gist)을 이 이름으로 찾음
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    readonly string _token;
    string _id;
    public Gist(string token) { _token = token; }

    public sealed record Memo(string Name, string Text, DateTime Updated);

    HttpRequestMessage R(HttpMethod m, string url, JsonNode body = null)
    {
        var r = new HttpRequestMessage(m, "https://api.github.com" + url);
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        r.Headers.UserAgent.ParseAdd("PassOver/" + Settings.Version);
        r.Headers.Accept.ParseAdd("application/vnd.github+json");
        if (body != null) r.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return r;
    }

    async Task<JsonNode> Send(HttpRequestMessage r)
    {
        using var res = await Http.SendAsync(r);
        string t = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException(res.StatusCode == System.Net.HttpStatusCode.Unauthorized ? "GitHub 토큰이 맞지 않습니다 (gist 권한 필요)" : $"GitHub {(int)res.StatusCode}: {(string)(JsonNode.Parse(t)?["message"]) ?? t}");
        return string.IsNullOrEmpty(t) ? null : JsonNode.Parse(t);
    }

    async Task<string> Id()
    {
        if (_id != null) return _id;
        for (int page = 1; page <= 10; page++)
        {
            var arr = await Send(R(HttpMethod.Get, $"/gists?per_page=100&page={page}")) as JsonArray;
            if (arr == null || arr.Count == 0) break;
            var g = arr.FirstOrDefault(x => (string)x?["description"] == Desc);
            if (g != null) return _id = (string)g["id"];
        }
        var created = await Send(R(HttpMethod.Post, "/gists", new JsonObject
        {
            ["description"] = Desc, ["public"] = false,
            ["files"] = new JsonObject { ["README.md"] = new JsonObject { ["content"] = "PassOver 클라우드 메모 · PassOver cloud memos" } }
        }));
        return _id = (string)created["id"];
    }

    public async Task<List<Memo>> List()
    {
        var g = await Send(R(HttpMethod.Get, "/gists/" + await Id()));
        var upd = DateTime.TryParse((string)g["updated_at"], out var u) ? u : DateTime.Now;
        var list = new List<Memo>();
        foreach (var (name, f) in (g["files"] as JsonObject) ?? new JsonObject())
        {
            if (name == "README.md") continue;
            string text = (string)f?["content"];
            if ((bool?)f?["truncated"] == true && f?["raw_url"] is JsonNode ru)
                text = await Http.GetStringAsync((string)ru);
            list.Add(new Memo(name, text ?? "", upd));
        }
        return list.OrderByDescending(m => m.Name).ToList();
    }

    /// <summary>name 이 없으면 새 메모 (memo-YYYYMMDD-HHMMSS.md)</summary>
    public async Task<string> Save(string name, string text)
    {
        name ??= $"memo-{DateTime.Now:yyyyMMdd-HHmmss}.md";
        await Send(R(HttpMethod.Patch, "/gists/" + await Id(), new JsonObject { ["files"] = new JsonObject { [name] = new JsonObject { ["content"] = text.Length == 0 ? " " : text } } }));
        return name;
    }

    public async Task Delete(string name) =>
        await Send(R(HttpMethod.Patch, "/gists/" + await Id(), new JsonObject { ["files"] = new JsonObject { [name] = null } }));

    public async Task<string> Url() => "https://gist.github.com/" + await Id();
}
