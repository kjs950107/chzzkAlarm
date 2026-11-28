using System;
using System.Collections.Generic;

namespace ChzzkAlarm.Core;

/// <summary>등록한 스트리머 (data.json에 저장)</summary>
public sealed class Streamer
{
    public string ChannelId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ImageUrl { get; set; }

    /// <summary>방송 시작 알림</summary>
    public bool NotifyLive { get; set; } = true;

    /// <summary>방송 중 게임(카테고리) 바뀌면 알림</summary>
    public bool NotifyCategoryChange { get; set; } = true;

    /// <summary>관심 게임 태그에 걸릴 때만 알림 (방송 시작·게임 변경 알림은 관심 게임일 때만)</summary>
    public bool OnlyKeywordMatch { get; set; }

    /// <summary>이 스트리머 알림 전부 끄기 (목록에는 계속 표시)</summary>
    public bool Muted { get; set; }
}

public sealed class AppSettings
{
    /// <summary>확인 주기 (초). 최소 20초</summary>
    public int PollSeconds { get; set; } = 60;

    /// <summary>관심 게임 태그 / 키워드. "=롤" 처럼 앞에 = 를 붙이면 완전히 같을 때만</summary>
    public List<string> Keywords { get; set; } = new();

    /// <summary>방송 제목도 키워드 검사</summary>
    public bool MatchTitle { get; set; }

    /// <summary>앱을 켰을 때 이미 방송 중인 스트리머도 알림</summary>
    public bool NotifyLiveOnStartup { get; set; } = true;

    public bool PlaySound { get; set; } = true;

    /// <summary>알림 팝업 표시 시간 (초)</summary>
    public int ToastSeconds { get; set; } = 10;

    /// <summary>관심 게임 알림은 직접 닫을 때까지 유지</summary>
    public bool KeepKeywordToast { get; set; } = true;

    /// <summary>전체 화면 게임/프레젠테이션 중엔 팝업을 미뤘다가 끝나면 표시</summary>
    public bool HoldWhileFullscreen { get; set; }

    /// <summary>방송이 꺼졌다가 이 시간 안에 같은 게임으로 다시 켜지면 (끊김/재송출) 알림 안 함</summary>
    public int ReconnectGraceMinutes { get; set; } = 5;
}

/// <summary>알림 기록</summary>
public sealed class AlertRecord
{
    public DateTime Time { get; set; }
    public string ChannelId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string? Category { get; set; }
    public string? Title { get; set; }
    public List<string> Keywords { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public string KeywordText => Keywords.Count > 0 ? KeywordMatcher.Display(Keywords) : "";
}

public sealed class AppData
{
    public int Version { get; set; } = 1;
    public AppSettings Settings { get; set; } = new();
    public List<Streamer> Streamers { get; set; } = new();
    public List<AlertRecord> History { get; set; } = new();

    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
}

/// <summary>한 번 확인했을 때의 방송 상태 (live-status API 결과)</summary>
public sealed class LiveSnapshot
{
    public bool IsLive { get; init; }
    public string Title { get; init; } = "";
    /// <summary>카테고리 ID (예: League_of_Legends)</summary>
    public string? CategoryId { get; init; }
    /// <summary>카테고리 이름 (예: 리그 오브 레전드)</summary>
    public string? CategoryName { get; init; }
    /// <summary>GAME / ETC 등</summary>
    public string? CategoryType { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public int Viewers { get; init; }
    public bool Adult { get; init; }

    public static LiveSnapshot Offline { get; } = new() { IsLive = false };

    public string CategoryDisplay =>
        !string.IsNullOrWhiteSpace(CategoryName) ? CategoryName!
        : !string.IsNullOrWhiteSpace(CategoryId) ? CategoryId!
        : "카테고리 없음";
}

/// <summary>스트리머별 실행 중 상태 (저장 안 함)</summary>
public sealed class LiveState
{
    public LiveSnapshot? Last { get; set; }
    public DateTime? OpenedAt { get; set; }
    public bool OpenDateResolved { get; set; }
    public DateTime? LastClosedAt { get; set; }
    public string? LastClosedCategoryKey { get; set; }
    /// <summary>이번 방송에서 현재 걸려 있는 키워드 (새로 걸릴 때만 알림)</summary>
    public HashSet<string> MatchedKeywords { get; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTime? LastCheckedAt { get; set; }
    public string? Error { get; set; }
}

public sealed class ChannelInfo
{
    public string ChannelId { get; init; } = "";
    public string Name { get; init; } = "";
    public string? ImageUrl { get; init; }
    public int Followers { get; init; }
    public bool IsLive { get; init; }
    public bool Verified { get; init; }
}

public sealed class LiveDetail
{
    public DateTime? OpenDate { get; init; }
    public string? ThumbnailUrl { get; init; }
}
