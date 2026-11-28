using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using ChzzkAlarm.Core;

namespace ChzzkAlarm;

public partial class SettingsWindow : Window
{
    private readonly App _app = App.Instance;

    public SettingsWindow()
    {
        InitializeComponent();
        var s = _app.Data.Settings;
        KeywordsBox.Text = string.Join(Environment.NewLine, s.Keywords);
        MatchTitleBox.IsChecked = s.MatchTitle;
        PollBox.Text = s.PollSeconds.ToString();
        ToastSecondsBox.Text = s.ToastSeconds.ToString();
        GraceBox.Text = s.ReconnectGraceMinutes.ToString();
        KeepKeywordBox.IsChecked = s.KeepKeywordToast;
        StartupLiveBox.IsChecked = s.NotifyLiveOnStartup;
        SoundBox.IsChecked = s.PlaySound;
        HoldBox.IsChecked = s.HoldWhileFullscreen;
        AutoStartBox.IsChecked = AutoStart.IsEnabled;
    }

    private static int ParseInt(string text, int fallback, int min, int max) =>
        int.TryParse(text.Trim(), out var v) ? Math.Clamp(v, min, max) : fallback;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = _app.Data.Settings;
        s.Keywords = KeywordMatcher.CleanKeywords(KeywordsBox.Text.Split('\n'));
        s.MatchTitle = MatchTitleBox.IsChecked == true;
        s.PollSeconds = ParseInt(PollBox.Text, s.PollSeconds, 20, 3600);
        s.ToastSeconds = ParseInt(ToastSecondsBox.Text, s.ToastSeconds, 3, 120);
        s.ReconnectGraceMinutes = ParseInt(GraceBox.Text, s.ReconnectGraceMinutes, 0, 120);
        s.KeepKeywordToast = KeepKeywordBox.IsChecked == true;
        s.NotifyLiveOnStartup = StartupLiveBox.IsChecked == true;
        s.PlaySound = SoundBox.IsChecked == true;
        s.HoldWhileFullscreen = HoldBox.IsChecked == true;
        AutoStart.Set(AutoStartBox.IsChecked == true);
        DialogResult = true;
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) => App.OpenUrl(_app.Storage.Folder);

    private void TestToast_Click(object sender, RoutedEventArgs e)
    {
        var demo = new Streamer { ChannelId = "00000000000000000000000000000000", Name = "테스트 스트리머" };
        var snap = new LiveSnapshot
        {
            IsLive = true, Title = "알림 테스트 방송입니다", CategoryId = "League_of_Legends",
            CategoryName = "리그 오브 레전드", Tags = new[] { "롤", "솔랭" }, Viewers = 1234,
        };
        var kw = KeywordMatcher.CleanKeywords(KeywordsBox.Text.Split('\n')).Take(1).ToList();
        _app.Toasts.ShowAlerts(new List<Alert>
        {
            new() { Streamer = demo, Snapshot = snap, Kind = AlertKind.LiveStarted,
                    MatchedKeywords = kw.Count > 0 ? kw : new List<string> { "롤" } },
        }, _app.Data.Settings, isTest: true);
    }
}
