using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ChzzkAlarm.Core;

public sealed class PollResult
{
    public List<Alert> Alerts { get; init; } = new();
    public bool IsStartup { get; init; }
    public DateTime Time { get; init; }
}

/// <summary>
/// 등록한 스트리머들을 주기적으로 확인.
/// UI 스레드에서 RunAsync 를 시작하면 결과 이벤트도 UI 스레드에서 올라온다 (await 가 원래 스레드로 돌아옴).
/// </summary>
public sealed class Poller
{
    private readonly ChzzkApi _api;
    private readonly Func<AppData> _data;
    private readonly Dictionary<string, LiveState> _states = new(StringComparer.OrdinalIgnoreCase);
    private TaskCompletionSource<bool> _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _busy;
    private bool _polledOnce;
    private HashSet<string>? _startupIds; // 앱 시작 때 등록돼 있던 스트리머 (아직 한 번도 확인 성공 못 한 것)

    public event Action<PollResult>? Completed;
    public DateTime? LastPollAt { get; private set; }
    public bool IsBusy => _busy;

    public Poller(ChzzkApi api, Func<AppData> data)
    {
        _api = api;
        _data = data;
    }

    public LiveState? GetState(string channelId) =>
        _states.TryGetValue(channelId, out var s) ? s : null;

    public void Forget(string channelId) => _states.Remove(channelId);

    /// <summary>기다리는 중이면 바로 확인</summary>
    public void TriggerNow() => _wake.TrySetResult(true);

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await PollOnceAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch { /* 개별 오류는 상태에 기록됨 */ }

            var seconds = Math.Max(20, _data().Settings.PollSeconds);
            var wake = _wake.Task;
            try { await Task.WhenAny(Task.Delay(TimeSpan.FromSeconds(seconds), ct), wake); }
            catch (OperationCanceledException) { return; }
            if (wake.IsCompleted) _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public async Task PollOnceAsync(CancellationToken ct)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var data = _data();
            var settings = data.Settings;
            bool startup = !_polledOnce;
            _startupIds ??= new HashSet<string>(data.Streamers.Select(x => x.ChannelId), StringComparer.OrdinalIgnoreCase);
            var alerts = new List<Alert>();

            foreach (var s in data.Streamers.ToList())
            {
                ct.ThrowIfCancellationRequested();
                if (!_states.TryGetValue(s.ChannelId, out var st))
                    _states[s.ChannelId] = st = new LiveState();

                // 앱 켤 때 있던 스트리머 → 설정대로 "방송 중" 알림, 나중에 추가한 스트리머 → 조용히
                // (시작 때 인터넷이 안 돼서 실패했어도, 처음 성공한 확인을 시작 확인으로 취급)
                var mode = !_startupIds.Contains(s.ChannelId) ? FirstCheckMode.Silent
                    : settings.NotifyLiveOnStartup ? FirstCheckMode.NotifyAll
                    : FirstCheckMode.KeywordsOnly;

                try
                {
                    var snap = await _api.GetLiveStatusAsync(s.ChannelId, ct);
                    st.LastCheckedAt = DateTime.Now;
                    if (snap == null) { st.Error = "응답 형식이 이상해요"; continue; }
                    st.Error = null;
                    _startupIds.Remove(s.ChannelId);

                    var alert = ChangeDetector.Evaluate(s, st, snap, settings, DateTime.Now, mode);

                    if (snap.IsLive && !st.OpenDateResolved)
                    {
                        try
                        {
                            var detail = await _api.GetLiveDetailAsync(s.ChannelId, ct);
                            if (detail?.OpenDate != null) st.OpenedAt = detail.OpenDate;
                            st.OpenDateResolved = true;
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                        catch { /* 시작 시각은 못 받아도 그만 */ }
                    }

                    if (alert != null)
                    {
                        alert.OpenedAt = st.OpenedAt;
                        alerts.Add(alert);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (TaskCanceledException) { st.Error = "응답 시간 초과"; }
                catch (HttpRequestException ex) { st.Error = ex.StatusCode != null ? $"서버 오류 ({(int)ex.StatusCode.Value})" : "인터넷 연결 확인"; }
                catch (Exception ex) { st.Error = ex.GetType().Name; }

                await Task.Delay(200, ct); // 연속 호출 간격
            }

            _polledOnce = true;
            LastPollAt = DateTime.Now;
            Completed?.Invoke(new PollResult { Alerts = alerts, IsStartup = startup, Time = DateTime.Now });
        }
        finally
        {
            _busy = false;
        }
    }
}
