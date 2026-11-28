using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ChzzkAlarm.Core;

/// <summary>
/// 치지직 웹이 쓰는 공개 API (로그인/키 필요 없음, 비공식이라 바뀔 수 있음)
///  - 방송 상태:  GET /polling/v2/channels/{id}/live-status
///  - 방송 상세:  GET /service/v2/channels/{id}/live-detail   (시작 시각, 썸네일)
///  - 채널 정보:  GET /service/v1/channels/{id}
///  - 채널 검색:  GET /service/v1/search/channels?keyword=..&offset=0&size=..
/// </summary>
public sealed class ChzzkApi : IDisposable
{
    private readonly HttpClient _http;

    public ChzzkApi()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.chzzk.naver.com"),
            Timeout = TimeSpan.FromSeconds(10),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public void Dispose() => _http.Dispose();

    private async Task<string> GetAsync(string path, CancellationToken ct)
    {
        using var resp = await _http.GetAsync(path, ct).ConfigureAwait(true);
        if (resp.StatusCode == HttpStatusCode.NotFound) return "{\"code\":404,\"content\":null}";
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(true);
    }

    public async Task<LiveSnapshot?> GetLiveStatusAsync(string channelId, CancellationToken ct = default) =>
        ParseLiveStatus(await GetAsync($"/polling/v2/channels/{channelId}/live-status", ct));

    public async Task<LiveDetail?> GetLiveDetailAsync(string channelId, CancellationToken ct = default) =>
        ParseLiveDetail(await GetAsync($"/service/v2/channels/{channelId}/live-detail", ct));

    public async Task<ChannelInfo?> GetChannelAsync(string channelId, CancellationToken ct = default) =>
        ParseChannel(await GetAsync($"/service/v1/channels/{channelId}", ct));

    public async Task<List<ChannelInfo>> SearchChannelsAsync(string keyword, int size = 20, CancellationToken ct = default) =>
        ParseSearch(await GetAsync($"/service/v1/search/channels?keyword={Uri.EscapeDataString(keyword)}&offset=0&size={size}", ct));

    // ───────────── 파싱 (테스트용으로 public static) ─────────────

    /// <summary>null = 응답이 이상함(오류 취급). content 가 비어 있으면 오프라인.</summary>
    public static LiveSnapshot? ParseLiveStatus(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var code = Int(root, "code");
        if (code is not null and not 200 and not 404) return null;
        if (!root.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.Object)
            return code is null ? null : LiveSnapshot.Offline;

        return new LiveSnapshot
        {
            IsLive = string.Equals(Str(c, "status"), "OPEN", StringComparison.OrdinalIgnoreCase),
            Title = (Str(c, "liveTitle") ?? "").Trim(),
            CategoryId = NullIfEmpty(Str(c, "liveCategory")),
            CategoryName = NullIfEmpty(Str(c, "liveCategoryValue")),
            CategoryType = NullIfEmpty(Str(c, "categoryType")),
            Tags = StrArray(c, "tags"),
            Viewers = Int(c, "concurrentUserCount") ?? 0,
            Adult = Bool(c, "adult"),
        };
    }

    public static LiveDetail? ParseLiveDetail(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.Object) return null;

        DateTime? open = null;
        var s = Str(c, "openDate");
        if (s != null && DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal, out var d))
            open = d; // 치지직은 한국 시간으로 줌 (PC도 한국 시간이라고 가정)

        var thumb = Str(c, "liveImageUrl");
        if (thumb != null) thumb = thumb.Replace("{type}", "480");
        return new LiveDetail { OpenDate = open, ThumbnailUrl = NullIfEmpty(thumb) };
    }

    public static ChannelInfo? ParseChannel(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.Object) return null;
        return ReadChannel(c);
    }

    public static List<ChannelInfo> ParseSearch(string json)
    {
        var list = new List<ChannelInfo>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.Object) return list;
        if (!c.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in data.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var ch = item.TryGetProperty("channel", out var x) && x.ValueKind == JsonValueKind.Object ? x : item;
            var info = ReadChannel(ch);
            if (info != null) list.Add(info);
        }
        return list;
    }

    private static ChannelInfo? ReadChannel(JsonElement c)
    {
        var id = Str(c, "channelId");
        if (string.IsNullOrEmpty(id)) return null;
        return new ChannelInfo
        {
            ChannelId = id,
            Name = Str(c, "channelName") ?? id,
            ImageUrl = NullIfEmpty(Str(c, "channelImageUrl")),
            Followers = Int(c, "followerCount") ?? 0,
            IsLive = Bool(c, "openLive"),
            Verified = Bool(c, "verifiedMark"),
        };
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string> StrArray(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array) return Array.Empty<string>();
        var list = new List<string>();
        foreach (var x in v.EnumerateArray())
            if (x.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(x.GetString()))
                list.Add(x.GetString()!.Trim());
        return list;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
