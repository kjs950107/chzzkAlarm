using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ChzzkAlarm.Core;

/// <summary>
/// 관심 게임 키워드가 방송 카테고리 / 태그 / (선택) 제목에 걸리는지 검사.
/// 대소문자, 공백, : · - _ 같은 기호는 무시하고 비교한다.
///  - "리그오브레전드"  → 카테고리 "리그 오브 레전드" 에 걸림 (포함)
///  - "=롤"            → 태그/카테고리가 정확히 "롤" 일 때만 (롤플레잉 같은 건 제외)
/// </summary>
public static class KeywordMatcher
{
    private static readonly Regex Strip = new(@"[\s:·\-_.,!?'""()\[\]]+", RegexOptions.Compiled);

    public static string Normalize(string? s) =>
        string.IsNullOrEmpty(s) ? "" : Strip.Replace(s, "").ToLowerInvariant();

    /// <summary>키워드 목록 정리: 공백 줄 제거, 중복 제거, # 접두어 제거</summary>
    public static List<string> CleanKeywords(IEnumerable<string> raw)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in raw)
        {
            var k = (line ?? "").Trim();
            if (k.StartsWith("=")) k = "=" + k.Substring(1).Trim().TrimStart('#');
            else k = k.TrimStart('#').Trim();
            if (k.Length == 0 || k == "=") continue;
            if (seen.Add(k)) result.Add(k);
        }
        return result;
    }

    /// <summary>걸린 키워드 목록 (설정에 적힌 그대로 반환)</summary>
    public static List<string> Match(LiveSnapshot snap, IEnumerable<string> keywords, bool matchTitle)
    {
        var matched = new List<string>();
        if (!snap.IsLive) return matched;

        var fields = new List<string>();
        void Add(string? v) { var n = Normalize(v); if (n.Length > 0) fields.Add(n); }
        Add(snap.CategoryName);
        Add(snap.CategoryId);
        foreach (var t in snap.Tags) Add(t);
        var title = matchTitle ? Normalize(snap.Title) : "";

        foreach (var raw in keywords)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            bool exact = raw.StartsWith("=");
            var key = Normalize(exact ? raw.Substring(1) : raw);
            if (key.Length == 0) continue;

            bool hit = exact
                ? fields.Any(f => f == key)
                : fields.Any(f => f.Contains(key, StringComparison.Ordinal));
            if (!hit && matchTitle && !exact && title.Contains(key, StringComparison.Ordinal)) hit = true;

            if (hit && !matched.Contains(raw, StringComparer.OrdinalIgnoreCase)) matched.Add(raw);
        }
        return matched;
    }

    public static string Display(IEnumerable<string> keywords) =>
        string.Join(", ", keywords.Select(k => k.StartsWith("=") ? k.Substring(1) : k));
}

public static class ChannelIdParser
{
    private static readonly Regex Id = new(@"(?<![0-9a-fA-F])([0-9a-fA-F]{32})(?![0-9a-fA-F])", RegexOptions.Compiled);

    /// <summary>
    /// 채널 ID(32자리 16진수), 또는 https://chzzk.naver.com/{id}, /live/{id} 주소에서 ID 추출.
    /// 없으면 null (→ 이름 검색으로 처리)
    /// </summary>
    public static string? TryParse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var m = Id.Match(input.Trim());
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    public static string LiveUrl(string channelId) => $"https://chzzk.naver.com/live/{channelId}";
    public static string ChannelUrl(string channelId) => $"https://chzzk.naver.com/{channelId}";
}
