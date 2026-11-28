using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ChzzkAlarm.Core;

namespace ChzzkAlarm;

public partial class App : Application
{
    private const string MutexName = "ChzzkAlarm_SingleInstance";
    private const string ShowEventName = "ChzzkAlarm_ShowWindow";

    public static App Instance => (App)Current;

    public Storage Storage { get; } = new();
    public AppData Data { get; private set; } = new();
    public ChzzkApi Api { get; } = new();
    public Poller Poller { get; private set; } = null!;
    public ToastManager Toasts { get; private set; } = null!;
    public ObservableCollection<StreamerRow> Rows { get; } = new();
    public ObservableCollection<AlertRecord> History { get; } = new();

    /// <summary>트레이 메뉴 "알림 일시 중지" (저장 안 함)</summary>
    public bool NotificationsPaused { get; set; }

    public event Action? StatusChanged;

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private TrayIcon? _tray;
    private MainWindow? _main;
    private readonly CancellationTokenSource _cts = new();
    private DispatcherTimer? _tick;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // ── 중복 실행 방지: 이미 켜져 있으면 그쪽 창을 띄우고 종료 ──
        _mutex = new Mutex(true, MutexName, out bool isFirst);
        if (!isFirst)
        {
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            Shutdown();
            return;
        }
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        ThreadPool.RegisterWaitForSingleObject(_showEvent,
            (_, _) => Dispatcher.BeginInvoke(new Action(ShowMainWindow)), null, Timeout.Infinite, false);

        DispatcherUnhandledException += (_, ev) =>
        {
            Storage.Log(ev.Exception.ToString());
            ev.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, ev) => { Storage.Log(ev.Exception.ToString()); ev.SetObserved(); };

        Data = Storage.Load();
        foreach (var s in Data.Streamers) Rows.Add(new StreamerRow(s));
        foreach (var h in Data.History.OrderByDescending(h => h.Time)) History.Add(h);

        Toasts = new ToastManager();
        Poller = new Poller(Api, () => Data);
        Poller.Completed += OnPollCompleted;

        _tray = new TrayIcon(this);

        // 방송 경과 시간 표시 갱신
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _tick.Tick += (_, _) => { foreach (var r in Rows) r.RefreshElapsed(); };
        _tick.Start();

        bool startInTray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        if (!startInTray || Data.Streamers.Count == 0) ShowMainWindow();

        _ = RunPollerAsync();
        _ = RefreshChannelInfoAsync();
    }

    private async Task RunPollerAsync()
    {
        try { await Poller.RunAsync(_cts.Token); }
        catch (Exception ex) { Storage.Log("poller: " + ex); }
    }

    /// <summary>스트리머 이름/프로필 사진이 바뀌었을 수 있으니 시작할 때 한 번 갱신</summary>
    private async Task RefreshChannelInfoAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(15));
        bool changed = false;
        foreach (var row in Rows.ToList())
        {
            try
            {
                var info = await Api.GetChannelAsync(row.Model.ChannelId, _cts.Token);
                if (info == null) continue;
                if (info.Name != row.Model.Name || info.ImageUrl != row.Model.ImageUrl)
                {
                    row.Model.Name = info.Name;
                    row.Model.ImageUrl = info.ImageUrl;
                    row.NotifyModelChanged();
                    changed = true;
                }
                await Task.Delay(300, _cts.Token);
            }
            catch (OperationCanceledException) { return; }
            catch { }
        }
        if (changed) Save();
    }

    private void OnPollCompleted(PollResult result)
    {
        foreach (var row in Rows) row.Update(Poller.GetState(row.Model.ChannelId), Data.Settings);

        if (result.Alerts.Count > 0)
        {
            foreach (var a in result.Alerts)
            {
                var rec = new AlertRecord
                {
                    Time = result.Time,
                    ChannelId = a.Streamer.ChannelId,
                    Name = a.Streamer.Name,
                    Kind = a.KindText,
                    Category = a.Kind == AlertKind.CategoryChanged && a.PreviousCategory != null
                        ? $"{a.PreviousCategory} → {a.Snapshot.CategoryDisplay}"
                        : a.Snapshot.CategoryDisplay,
                    Title = a.Snapshot.Title,
                    Keywords = a.MatchedKeywords.ToList(),
                };
                Data.History.Add(rec);
                History.Insert(0, rec);
            }
            while (Data.History.Count > 300) Data.History.RemoveAt(0);
            while (History.Count > 300) History.RemoveAt(History.Count - 1);
            Save();

            if (!NotificationsPaused) Toasts.ShowAlerts(result.Alerts, Data.Settings);
        }

        _tray?.UpdateStatus(Rows.Count(r => r.IsLive), Rows.Where(r => r.IsLive).Select(r => r.Name));
        StatusChanged?.Invoke();
    }

    // ───────────── 스트리머 관리 ─────────────

    public bool IsRegistered(string channelId) =>
        Data.Streamers.Any(s => s.ChannelId.Equals(channelId, StringComparison.OrdinalIgnoreCase));

    public void AddStreamer(ChannelInfo info)
    {
        if (IsRegistered(info.ChannelId)) return;
        var s = new Streamer { ChannelId = info.ChannelId, Name = info.Name, ImageUrl = info.ImageUrl };
        Data.Streamers.Add(s);
        Rows.Add(new StreamerRow(s));
        Save();
        Poller.TriggerNow();
    }

    public void RemoveStreamer(StreamerRow row)
    {
        Data.Streamers.Remove(row.Model);
        Rows.Remove(row);
        Poller.Forget(row.Model.ChannelId);
        Save();
        _tray?.UpdateStatus(Rows.Count(r => r.IsLive), Rows.Where(r => r.IsLive).Select(r => r.Name));
        StatusChanged?.Invoke();
    }

    public void ClearHistory()
    {
        Data.History.Clear();
        History.Clear();
        Save();
    }

    public void Save()
    {
        try { Storage.Save(Data); }
        catch (Exception ex) { Storage.Log("save: " + ex); }
    }

    // ───────────── 창 ─────────────

    public void ShowMainWindow()
    {
        if (_main == null)
        {
            _main = new MainWindow();
            _main.Closed += (_, _) => _main = null;
        }
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    public void ShowSettings(Window? owner = null)
    {
        var w = new SettingsWindow();
        if (owner != null && owner.IsVisible) w.Owner = owner;
        else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (w.ShowDialog() == true)
        {
            Save();
            foreach (var row in Rows) row.Update(Poller.GetState(row.Model.ChannelId), Data.Settings);
            Poller.TriggerNow();
        }
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    public void ExitApp()
    {
        _cts.Cancel();
        Save();
        _tray?.Dispose();
        Toasts.CloseAll();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }
}
