using System;
using System.Collections.Generic;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Threading;
using ChzzkAlarm.Core;

namespace ChzzkAlarm;

/// <summary>알림 팝업을 오른쪽 아래에 쌓아서 표시 (최대 4개, 나머지는 대기)</summary>
public sealed class ToastManager
{
    private const int MaxVisible = 4;
    private readonly List<ToastWindow> _open = new();
    private readonly Queue<(ToastContent content, bool sound)> _pending = new();
    private readonly DispatcherTimer _holdTimer;
    private bool _holdEnabled;

    public ToastManager()
    {
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _holdTimer.Tick += (_, _) => Pump();
    }

    public void ShowAlerts(IReadOnlyList<Alert> alerts, AppSettings settings, bool isTest = false)
    {
        _holdEnabled = settings.HoldWhileFullscreen && !isTest;
        var list = alerts.ToList();

        // 앱 켰을 때 이미 방송 중인 사람이 여럿이면 하나로 묶기
        var already = list.Where(a => a.Kind == AlertKind.AlreadyLive).ToList();
        if (already.Count >= 2)
        {
            list.RemoveAll(a => a.Kind == AlertKind.AlreadyLive);
            Enqueue(Summary(already, settings), settings.PlaySound);
        }

        foreach (var a in list) Enqueue(FromAlert(a, settings, isTest), settings.PlaySound);
        Pump();
    }

    private static ToastContent FromAlert(Alert a, AppSettings settings, bool isTest)
    {
        var snap = a.Snapshot;
        string kind = a.Kind switch
        {
            AlertKind.LiveStarted => "🔴 방송 시작",
            AlertKind.AlreadyLive => "🔴 방송 중",
            AlertKind.CategoryChanged => "🎮 게임 변경",
            _ => "★ 관심 게임",
        };
        if (a.IsKeywordMatch && a.Kind != AlertKind.KeywordOnly) kind += "  ·  ★ 관심 게임";
        if (isTest) kind = "[테스트] " + kind;

        string category = a.Kind == AlertKind.CategoryChanged && a.PreviousCategory != null
            ? $"{a.PreviousCategory}  →  {snap.CategoryDisplay}"
            : snap.CategoryDisplay;

        bool highlight = a.IsKeywordMatch;
        var channelId = a.Streamer.ChannelId;
        return new ToastContent
        {
            Kind = kind,
            Name = a.Streamer.Name,
            Category = category,
            Title = snap.Title,
            Keyword = highlight ? "★ " + KeywordMatcher.Display(a.MatchedKeywords) : "",
            ImageUrl = string.IsNullOrWhiteSpace(a.Streamer.ImageUrl) ? null : a.Streamer.ImageUrl,
            Highlight = highlight,
            Seconds = highlight && settings.KeepKeywordToast ? 0 : settings.ToastSeconds,
            OnClick = isTest ? null : () => App.OpenUrl(ChannelIdParser.LiveUrl(channelId)),
        };
    }

    private static ToastContent Summary(List<Alert> alerts, AppSettings settings)
    {
        const int maxLines = 8;
        var lines = alerts.Take(maxLines)
            .Select(a => $"{(a.IsKeywordMatch ? "★ " : "")}{a.Streamer.Name}  ·  {a.Snapshot.CategoryDisplay}")
            .ToList();
        if (alerts.Count > maxLines) lines.Add($"외 {alerts.Count - maxLines}명");

        var starred = alerts.Where(a => a.IsKeywordMatch).ToList();
        bool highlight = starred.Count > 0;
        return new ToastContent
        {
            Kind = "🔴 지금 방송 중",
            Name = $"{alerts.Count}명이 방송하고 있어요",
            Category = string.Join("\n", lines),
            Keyword = highlight
                ? "★ 관심 게임: " + string.Join(", ", starred.Select(a => $"{a.Streamer.Name}({KeywordMatcher.Display(a.MatchedKeywords)})"))
                : "",
            ImageUrl = "", // 프로필 칸 숨김
            Highlight = highlight,
            Seconds = highlight && settings.KeepKeywordToast ? 0 : settings.ToastSeconds + 5,
            OnClick = () => App.Instance.ShowMainWindow(),
        };
    }

    private void Enqueue(ToastContent c, bool sound) => _pending.Enqueue((c, sound));

    private void Pump()
    {
        if (_pending.Count == 0) { _holdTimer.Stop(); return; }

        if (_holdEnabled && Native.IsFullscreenBusy())
        {
            _holdTimer.Start(); // 전체 화면 끝나면 표시
            return;
        }
        _holdTimer.Stop();

        bool playSound = false, starSound = false;
        while (_open.Count < MaxVisible && _pending.Count > 0)
        {
            var (c, sound) = _pending.Dequeue();
            var w = new ToastWindow(c);
            var area = SystemParameters.WorkArea;
            w.Left = area.Right - w.Width;
            w.Top = area.Bottom; // 일단 화면 아래, Reflow 에서 제자리로
            w.Closed += (_, _) => { _open.Remove(w); Reflow(); Pump(); };
            w.SizeChanged += (_, _) => Reflow();
            _open.Add(w);
            w.Show();
            playSound |= sound;
            starSound |= sound && c.Highlight;
        }
        Reflow();

        if (playSound)
        {
            try { (starSound ? SystemSounds.Exclamation : SystemSounds.Asterisk).Play(); } catch { }
        }
    }

    private void Reflow()
    {
        var area = SystemParameters.WorkArea;
        double y = area.Bottom - 4;
        foreach (var w in _open) // 먼저 뜬 게 맨 아래
        {
            double h = w.ActualHeight > 0 ? w.ActualHeight : 120;
            y -= h;
            w.Left = area.Right - w.Width - 4;
            w.Top = y;
        }
    }

    public void CloseAll()
    {
        _pending.Clear();
        foreach (var w in _open.ToList()) w.Close();
    }
}
