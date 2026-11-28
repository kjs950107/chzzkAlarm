using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ChzzkAlarm.Core;

namespace ChzzkAlarm;

public partial class MainWindow : Window
{
    private readonly App _app = App.Instance;

    public MainWindow()
    {
        InitializeComponent();
        Icon = TrayIcon.CreateWindowIcon();

        StreamerList.ItemsSource = _app.Rows;
        var view = (ListCollectionView)CollectionViewSource.GetDefaultView(_app.Rows);
        view.SortDescriptions.Clear();
        view.SortDescriptions.Add(new SortDescription(nameof(StreamerRow.IsLive), ListSortDirection.Descending));
        view.SortDescriptions.Add(new SortDescription(nameof(StreamerRow.Name), ListSortDirection.Ascending));
        view.IsLiveSorting = true;
        view.LiveSortingProperties.Clear();
        view.LiveSortingProperties.Add(nameof(StreamerRow.IsLive));
        view.LiveSortingProperties.Add(nameof(StreamerRow.Name));

        HistoryList.ItemsSource = _app.History;

        RestorePlacement();
        _app.StatusChanged += UpdateHeader;
        _app.Rows.CollectionChanged += Rows_CollectionChanged;
        UpdateHeader();
    }

    private void Rows_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdateHeader();

    private void UpdateHeader()
    {
        int live = _app.Rows.Count(r => r.IsLive);
        LiveCountText.Text = _app.Rows.Count == 0 ? "치지직 방송 알림" : $"방송 중 {live}명 / {_app.Rows.Count}명";
        var last = _app.Poller.LastPollAt;
        LastPollText.Text = (last == null ? "확인 중…" : $"마지막 확인 {last:HH:mm:ss}")
                            + $" · {Math.Max(20, _app.Data.Settings.PollSeconds)}초마다"
                            + (_app.NotificationsPaused ? " · 알림 일시 중지됨" : "");
        EmptyText.Visibility = _app.Rows.Count == 0 && TabStreamers.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    // ───────── 상단 버튼 ─────────

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var w = new AddStreamerWindow { Owner = this };
        w.ShowDialog();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        LastPollText.Text = "확인 중…";
        _app.Poller.TriggerNow();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        _app.ShowSettings(this);
        UpdateHeader();
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (StreamerList == null || HistoryList == null) return; // InitializeComponent 중
        bool streamers = TabStreamers.IsChecked == true;
        StreamerList.Visibility = streamers ? Visibility.Visible : Visibility.Collapsed;
        HistoryList.Visibility = streamers ? Visibility.Collapsed : Visibility.Visible;
        ClearHistoryButton.Visibility = streamers ? Visibility.Collapsed : Visibility.Visible;
        UpdateHeader();
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "알림 기록을 모두 지울까요?", "치지직 방송 알림",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _app.ClearHistory();
    }

    // ───────── 목록 ─────────

    private static T? FindData<T>(object source) where T : class
    {
        var d = source as DependencyObject;
        while (d != null)
        {
            if (d is FrameworkElement fe && fe.DataContext is T t) return t;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    private void StreamerList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && IsInsideButton(d)) return;
        var row = FindData<StreamerRow>(e.OriginalSource);
        if (row == null) return;
        App.OpenUrl(row.IsLive ? ChannelIdParser.LiveUrl(row.Model.ChannelId) : ChannelIdParser.ChannelUrl(row.Model.ChannelId));
    }

    private static bool IsInsideButton(DependencyObject d)
    {
        while (d != null)
        {
            if (d is ButtonBase) return true;
            if (d is ListBoxItem) return false;
            d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    private void StreamerList_RightClick(object sender, MouseButtonEventArgs e)
    {
        var row = FindData<StreamerRow>(e.OriginalSource);
        if (row == null) return;
        var menu = BuildRowMenu(row);
        menu.PlacementTarget = StreamerList;
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void RowMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.DataContext is not StreamerRow row) return;
        var menu = BuildRowMenu(row);
        menu.PlacementTarget = b;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private ContextMenu BuildRowMenu(StreamerRow row)
    {
        var m = row.Model;
        var menu = new ContextMenu();

        MenuItem Check(string header, bool value, Action<bool> set, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = value, IsEnabled = enabled };
            item.Click += (_, _) => { set(item.IsChecked); row.NotifyModelChanged(); _app.Save(); };
            return item;
        }

        var title = new MenuItem { Header = m.Name, IsEnabled = false, FontWeight = FontWeights.Bold };
        menu.Items.Add(title);
        menu.Items.Add(new Separator());
        menu.Items.Add(Check("방송 시작 알림", m.NotifyLive, v => m.NotifyLive = v, !m.Muted));
        menu.Items.Add(Check("게임 바뀌면 알림", m.NotifyCategoryChange, v => m.NotifyCategoryChange = v, !m.Muted));
        menu.Items.Add(Check("관심 게임일 때만 알림", m.OnlyKeywordMatch, v => m.OnlyKeywordMatch = v, !m.Muted));
        menu.Items.Add(Check("이 스트리머 알림 끄기", m.Muted, v => m.Muted = v));
        menu.Items.Add(new Separator());

        var openLive = new MenuItem { Header = "방송 보기" };
        openLive.Click += (_, _) => App.OpenUrl(ChannelIdParser.LiveUrl(m.ChannelId));
        menu.Items.Add(openLive);
        var openChannel = new MenuItem { Header = "채널 열기" };
        openChannel.Click += (_, _) => App.OpenUrl(ChannelIdParser.ChannelUrl(m.ChannelId));
        menu.Items.Add(openChannel);
        menu.Items.Add(new Separator());

        var remove = new MenuItem { Header = "삭제" };
        remove.Click += (_, _) =>
        {
            if (MessageBox.Show(this, $"{m.Name} 을(를) 목록에서 삭제할까요?", "치지직 방송 알림",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                _app.RemoveStreamer(row);
        };
        menu.Items.Add(remove);
        return menu;
    }

    private void HistoryList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        var rec = FindData<AlertRecord>(e.OriginalSource);
        if (rec != null) App.OpenUrl(ChannelIdParser.LiveUrl(rec.ChannelId));
    }

    // ───────── 창 위치 / 닫기 ─────────

    private void RestorePlacement()
    {
        var d = _app.Data;
        if (d.WindowWidth is > 200 && d.WindowHeight is > 200)
        {
            Width = d.WindowWidth.Value;
            Height = d.WindowHeight.Value;
        }
        if (d.WindowLeft is double l && d.WindowTop is double t
            && l > SystemParameters.VirtualScreenLeft - 50 && t > SystemParameters.VirtualScreenTop - 50
            && l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100
            && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = l;
            Top = t;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // X 를 눌러도 종료하지 않고 트레이로 (종료는 트레이 메뉴에서)
        if (WindowState == WindowState.Normal)
        {
            _app.Data.WindowLeft = Left;
            _app.Data.WindowTop = Top;
            _app.Data.WindowWidth = Width;
            _app.Data.WindowHeight = Height;
            _app.Save();
        }
        _app.StatusChanged -= UpdateHeader;
        _app.Rows.CollectionChanged -= Rows_CollectionChanged;
        base.OnClosing(e);
    }
}
