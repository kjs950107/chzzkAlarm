using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using ChzzkAlarm.Core;

namespace ChzzkAlarm;

/// <summary>메인 창 목록 한 줄</summary>
public sealed class StreamerRow : INotifyPropertyChanged
{
    public Streamer Model { get; }
    private LiveState? _state;

    public StreamerRow(Streamer model) => Model = model;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void On([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    private void OnAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public string Name => Model.Name;
    public string Initial => string.IsNullOrEmpty(Model.Name) ? "?" : Model.Name.Substring(0, 1);
    public string? ImageUrl => string.IsNullOrWhiteSpace(Model.ImageUrl) ? null : Model.ImageUrl;

    public bool IsLive { get; private set; }
    public bool Checked { get; private set; }
    public string CategoryText { get; private set; } = "확인 중…";
    public string Title { get; private set; } = "";
    public string ViewersText { get; private set; } = "";
    public string ElapsedText { get; private set; } = "";
    public string TagsText { get; private set; } = "";
    public string MatchText { get; private set; } = "";
    public string ErrorText { get; private set; } = "";

    /// <summary>옵션 표시 (🔕 알림 끔, ★ 관심 게임만)</summary>
    public string OptionText =>
        Model.Muted ? "🔕"
        : Model.OnlyKeywordMatch ? "★만"
        : (!Model.NotifyLive && !Model.NotifyCategoryChange) ? "🔕" : "";

    public string OptionTooltip =>
        Model.Muted ? "이 스트리머 알림 꺼짐"
        : Model.OnlyKeywordMatch ? "관심 게임일 때만 알림"
        : (!Model.NotifyLive && !Model.NotifyCategoryChange) ? "방송 시작·게임 변경 알림 꺼짐 (관심 게임 알림만)" : "";

    public void Update(LiveState? st, AppSettings settings)
    {
        _state = st;
        var snap = st?.Last;
        Checked = snap != null;
        IsLive = snap?.IsLive == true;
        ErrorText = st?.Error ?? "";

        if (snap == null)
        {
            CategoryText = st?.Error != null ? "확인 실패" : "확인 중…";
            Title = ViewersText = TagsText = MatchText = ElapsedText = "";
        }
        else if (!snap.IsLive)
        {
            CategoryText = "오프라인";
            Title = ViewersText = TagsText = MatchText = ElapsedText = "";
        }
        else
        {
            CategoryText = snap.CategoryDisplay;
            Title = snap.Title;
            ViewersText = $"👤 {snap.Viewers:N0}";
            TagsText = snap.Tags.Count > 0 ? string.Join("  ", snap.Tags.Select(t => "#" + t)) : "";
            var matches = KeywordMatcher.Match(snap, settings.Keywords, settings.MatchTitle);
            MatchText = matches.Count > 0 ? "★ 관심 게임: " + KeywordMatcher.Display(matches) : "";
            ElapsedText = Elapsed(st!.OpenedAt);
        }
        OnAll();
        On(nameof(IsLive)); // 목록 정렬(방송 중 먼저)은 개별 속성 이름이 필요
    }

    public void RefreshElapsed()
    {
        if (!IsLive || _state == null) return;
        ElapsedText = Elapsed(_state.OpenedAt);
        On(nameof(ElapsedText));
    }

    public void NotifyModelChanged() { OnAll(); On(nameof(Name)); }

    private static string Elapsed(DateTime? openedAt)
    {
        if (openedAt == null) return "";
        var d = DateTime.Now - openedAt.Value;
        if (d.TotalMinutes < 1) return "방금 시작";
        if (d.TotalHours < 1) return $"{(int)d.TotalMinutes}분째";
        return $"{(int)d.TotalHours}시간 {d.Minutes}분째";
    }
}

public sealed class NonEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string s && s.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
