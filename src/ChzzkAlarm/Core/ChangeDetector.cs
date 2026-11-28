using System;
using System.Collections.Generic;
using System.Linq;

namespace ChzzkAlarm.Core;

public enum AlertKind
{
    /// <summary>방송 시작</summary>
    LiveStarted,
    /// <summary>앱을 켰을 때 이미 방송 중</summary>
    AlreadyLive,
    /// <summary>방송 중 게임 변경</summary>
    CategoryChanged,
    /// <summary>게임은 그대로인데 태그/제목이 바뀌어 관심 키워드에 새로 걸림</summary>
    KeywordOnly,
}

/// <summary>스트리머를 처음 확인할 때 어떻게 할지</summary>
public enum FirstCheckMode
{
    /// <summary>방송 중이면 "방송 중" 알림 + 키워드 알림</summary>
    NotifyAll,
    /// <summary>키워드에 걸릴 때만 알림</summary>
    KeywordsOnly,
    /// <summary>알림 없음 (방금 추가한 스트리머)</summary>
    Silent,
}

public sealed class Alert
{
    public Streamer Streamer { get; init; } = null!;
    public LiveSnapshot Snapshot { get; init; } = null!;
    public AlertKind Kind { get; init; }
    public string? PreviousCategory { get; init; }
    /// <summary>이번에 새로 걸린 관심 키워드</summary>
    public List<string> MatchedKeywords { get; init; } = new();
    public DateTime? OpenedAt { get; set; }
    public bool IsKeywordMatch => MatchedKeywords.Count > 0;

    public string KindText => Kind switch
    {
        AlertKind.LiveStarted => "방송 시작",
        AlertKind.AlreadyLive => "방송 중",
        AlertKind.CategoryChanged => "게임 변경",
        _ => "관심 게임",
    };
}

/// <summary>
/// 이전 상태와 이번 확인 결과를 비교해서 알림을 만들지 결정 (UI 없음 → 테스트 가능).
/// state 는 이 메서드 안에서 갱신된다.
/// </summary>
public static class ChangeDetector
{
    public static Alert? Evaluate(Streamer s, LiveState state, LiveSnapshot cur, AppSettings settings,
                                  DateTime now, FirstCheckMode firstCheck)
    {
        var prev = state.Last;
        state.Last = cur;

        // ── 방송 꺼짐 ──
        if (!cur.IsLive)
        {
            if (prev?.IsLive == true)
            {
                state.LastClosedAt = now;
                state.LastClosedCategoryKey = CategoryKey(prev);
            }
            // MatchedKeywords 는 일부러 유지: 잠깐 끊겼다가 다시 켜진 경우 다시 알리지 않으려고.
            // 새 방송으로 판단되면 아래에서 비운다.
            return null;
        }

        // ── 방송 중 ──
        AlertKind? kind = null;
        string? prevCategory = null;

        if (prev == null)
        {
            // 처음 확인
            state.MatchedKeywords.Clear();
            state.OpenedAt = null;
            state.OpenDateResolved = false;
            if (firstCheck == FirstCheckMode.Silent)
            {
                foreach (var k in KeywordMatcher.Match(cur, settings.Keywords, settings.MatchTitle))
                    state.MatchedKeywords.Add(k);
                return null;
            }
            if (firstCheck == FirstCheckMode.NotifyAll) kind = AlertKind.AlreadyLive;
        }
        else if (!prev.IsLive)
        {
            var grace = TimeSpan.FromMinutes(Math.Max(0, settings.ReconnectGraceMinutes));
            bool reconnect = state.LastClosedAt.HasValue
                             && now - state.LastClosedAt.Value <= grace
                             && state.LastClosedCategoryKey == CategoryKey(cur);
            if (!reconnect)
            {
                kind = AlertKind.LiveStarted;
                state.MatchedKeywords.Clear();
                state.OpenedAt = now;
                state.OpenDateResolved = false;
            }
        }
        else if (CategoryKey(prev) != CategoryKey(cur))
        {
            kind = AlertKind.CategoryChanged;
            prevCategory = prev.CategoryDisplay;
        }

        var matches = KeywordMatcher.Match(cur, settings.Keywords, settings.MatchTitle);
        var newMatches = matches.Where(k => !state.MatchedKeywords.Contains(k)).ToList();
        state.MatchedKeywords.Clear();
        foreach (var k in matches) state.MatchedKeywords.Add(k);

        // ── 스트리머별 설정 적용 ──
        if (s.Muted) return null;
        if (kind == AlertKind.LiveStarted && !s.NotifyLive) kind = null;
        if (kind == AlertKind.CategoryChanged && !s.NotifyCategoryChange) kind = null;
        if (s.OnlyKeywordMatch && newMatches.Count == 0) kind = null;

        if (kind == null && newMatches.Count == 0) return null;

        return new Alert
        {
            Streamer = s,
            Snapshot = cur,
            Kind = kind ?? AlertKind.KeywordOnly,
            PreviousCategory = prevCategory,
            MatchedKeywords = newMatches,
            OpenedAt = state.OpenedAt,
        };
    }

    /// <summary>카테고리 비교용 키 (ID 우선, 없으면 이름)</summary>
    public static string CategoryKey(LiveSnapshot s)
    {
        var k = !string.IsNullOrWhiteSpace(s.CategoryId) ? s.CategoryId : s.CategoryName;
        return (k ?? "").Trim().ToLowerInvariant();
    }
}
