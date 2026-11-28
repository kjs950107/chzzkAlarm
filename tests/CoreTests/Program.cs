using System;
using System.Collections.Generic;
using System.Linq;
using ChzzkAlarm.Core;

// 간단한 테스트 러너: dotnet run --project tests/CoreTests
int passed = 0, failed = 0;

void Check(string name, bool ok)
{
    if (ok) passed++;
    else { failed++; Console.WriteLine("  ✗ " + name); }
}

void Section(string name) => Console.WriteLine("■ " + name);

LiveSnapshot Live(string catId, string catName, params string[] tags) =>
    new() { IsLive = true, Title = "방송 제목", CategoryId = catId, CategoryName = catName, Tags = tags, Viewers = 100 };

var t0 = new DateTime(2026, 11, 23, 20, 0, 0);

// ───────── 채널 ID 파싱 ─────────
Section("채널 ID 파싱");
const string id = "75cbf189b3bb8f9f687d2aca0d0a382b";
Check("ID 그대로", ChannelIdParser.TryParse(id) == id);
Check("대문자", ChannelIdParser.TryParse(id.ToUpperInvariant()) == id);
Check("채널 주소", ChannelIdParser.TryParse($"https://chzzk.naver.com/{id}") == id);
Check("라이브 주소", ChannelIdParser.TryParse($"https://chzzk.naver.com/live/{id}?foo=1") == id);
Check("이름은 null", ChannelIdParser.TryParse("한동숙") == null);
Check("33자리는 아님", ChannelIdParser.TryParse(id + "a") == null);

// ───────── 키워드 ─────────
Section("키워드 매칭");
var lol = Live("League_of_Legends", "리그 오브 레전드", "롤", "솔랭");
Check("카테고리 이름 포함", KeywordMatcher.Match(lol, new[] { "리그오브레전드" }, false).Count == 1);
Check("카테고리 ID", KeywordMatcher.Match(lol, new[] { "league of legends" }, false).Count == 1);
Check("태그", KeywordMatcher.Match(lol, new[] { "솔랭" }, false).Count == 1);
Check("# 붙은 키워드 정리", KeywordMatcher.CleanKeywords(new[] { "#롤", " ", "롤", "=#롤" }).SequenceEqual(new[] { "롤", "=롤" }));
var rpg = Live("RPG", "롤플레잉 게임");
Check("포함 검색: 롤 → 롤플레잉 걸림", KeywordMatcher.Match(rpg, new[] { "롤" }, false).Count == 1);
Check("완전 일치: =롤 → 롤플레잉 안 걸림", KeywordMatcher.Match(rpg, new[] { "=롤" }, false).Count == 0);
Check("완전 일치: =롤 → 태그 롤 걸림", KeywordMatcher.Match(lol, new[] { "=롤" }, false).Count == 1);
var titled = new LiveSnapshot { IsLive = true, Title = "오늘은 로스트아크 숙제", CategoryId = "talk", CategoryName = "talk" };
Check("제목 검사 꺼짐", KeywordMatcher.Match(titled, new[] { "로스트아크" }, false).Count == 0);
Check("제목 검사 켜짐", KeywordMatcher.Match(titled, new[] { "로스트아크" }, true).Count == 1);
Check("오프라인은 안 걸림", KeywordMatcher.Match(LiveSnapshot.Offline, new[] { "롤" }, true).Count == 0);
Check("표시", KeywordMatcher.Display(new[] { "=롤", "로아" }) == "롤, 로아");

// ───────── 변경 감지 ─────────
Section("변경 감지");
AppSettings Settings(params string[] kw) => new() { Keywords = kw.ToList(), ReconnectGraceMinutes = 5 };

{
    var s = new Streamer { ChannelId = "a", Name = "A" };
    var st = new LiveState();
    var set = Settings();
    Check("시작 확인: 오프라인 → 알림 없음", ChangeDetector.Evaluate(s, st, LiveSnapshot.Offline, set, t0, FirstCheckMode.NotifyAll) == null);
    var a = ChangeDetector.Evaluate(s, st, Live("LoL", "롤"), set, t0.AddMinutes(1), FirstCheckMode.NotifyAll);
    Check("오프라인 → 방송 시작", a?.Kind == AlertKind.LiveStarted);
    Check("시작 시각 기록", st.OpenedAt == t0.AddMinutes(1));
    Check("같은 게임 계속 → 없음", ChangeDetector.Evaluate(s, st, Live("LoL", "롤"), set, t0.AddMinutes(2), FirstCheckMode.NotifyAll) == null);
    var c = ChangeDetector.Evaluate(s, st, Live("Valorant", "발로란트"), set, t0.AddMinutes(3), FirstCheckMode.NotifyAll);
    Check("게임 변경", c?.Kind == AlertKind.CategoryChanged && c.PreviousCategory == "롤");
    Check("종료 → 없음", ChangeDetector.Evaluate(s, st, LiveSnapshot.Offline, set, t0.AddMinutes(10), FirstCheckMode.NotifyAll) == null);
    Check("3분 뒤 같은 게임 재송출 → 없음",
        ChangeDetector.Evaluate(s, st, Live("Valorant", "발로란트"), set, t0.AddMinutes(13), FirstCheckMode.NotifyAll) == null);
    Check("재송출이면 시작 시각 유지", st.OpenedAt == t0.AddMinutes(1));
    ChangeDetector.Evaluate(s, st, LiveSnapshot.Offline, set, t0.AddMinutes(20), FirstCheckMode.NotifyAll);
    Check("3분 뒤 다른 게임으로 켜짐 → 방송 시작",
        ChangeDetector.Evaluate(s, st, Live("LoL", "롤"), set, t0.AddMinutes(23), FirstCheckMode.NotifyAll)?.Kind == AlertKind.LiveStarted);
    ChangeDetector.Evaluate(s, st, LiveSnapshot.Offline, set, t0.AddMinutes(30), FirstCheckMode.NotifyAll);
    Check("10분 뒤 같은 게임 → 방송 시작",
        ChangeDetector.Evaluate(s, st, Live("LoL", "롤"), set, t0.AddMinutes(40), FirstCheckMode.NotifyAll)?.Kind == AlertKind.LiveStarted);
}
{
    var s = new Streamer { ChannelId = "b", Name = "B" };
    var set = Settings("로스트아크");
    var st = new LiveState();
    Check("앱 시작 때 방송 중 → 방송 중", ChangeDetector.Evaluate(s, st, Live("LostArk", "로스트아크"), set, t0, FirstCheckMode.NotifyAll) is { Kind: AlertKind.AlreadyLive, IsKeywordMatch: true });

    st = new LiveState();
    var k = ChangeDetector.Evaluate(s, st, Live("LostArk", "로스트아크"), set, t0, FirstCheckMode.KeywordsOnly);
    Check("시작 알림 꺼져 있어도 관심 게임은 알림", k is { Kind: AlertKind.KeywordOnly, IsKeywordMatch: true });

    st = new LiveState();
    Check("방금 추가한 스트리머 → 조용히", ChangeDetector.Evaluate(s, st, Live("LostArk", "로스트아크"), set, t0, FirstCheckMode.Silent) == null);
    Check("…다음 확인에도 같은 키워드 다시 안 알림", ChangeDetector.Evaluate(s, st, Live("LostArk", "로스트아크"), set, t0.AddMinutes(1), FirstCheckMode.Silent) == null);
}
{
    var s = new Streamer { ChannelId = "c", Name = "C" };
    var set = Settings("마비노기");
    var st = new LiveState();
    ChangeDetector.Evaluate(s, st, LiveSnapshot.Offline, set, t0, FirstCheckMode.NotifyAll);
    var a = ChangeDetector.Evaluate(s, st, Live("talk", "talk"), set, t0.AddMinutes(1), FirstCheckMode.NotifyAll);
    Check("시작(관심 X)", a is { Kind: AlertKind.LiveStarted, IsKeywordMatch: false });
    var b = ChangeDetector.Evaluate(s, st, Live("Mabinogi", "마비노기"), set, t0.AddMinutes(30), FirstCheckMode.NotifyAll);
    Check("관심 게임으로 변경 → 게임 변경 + ★", b is { Kind: AlertKind.CategoryChanged, IsKeywordMatch: true });
    var c = ChangeDetector.Evaluate(s, st, Live("Mabinogi", "마비노기", "새태그"), set, t0.AddMinutes(31), FirstCheckMode.NotifyAll);
    Check("태그만 바뀜 → 없음", c == null);
    ChangeDetector.Evaluate(s, st, Live("talk", "talk"), set, t0.AddMinutes(40), FirstCheckMode.NotifyAll);
    var d = ChangeDetector.Evaluate(s, st, Live("Mabinogi", "마비노기"), set, t0.AddMinutes(50), FirstCheckMode.NotifyAll);
    Check("다시 관심 게임 → 다시 ★", d is { IsKeywordMatch: true });
}
{
    var set = Settings("발로란트");
    var only = new Streamer { ChannelId = "d", Name = "D", OnlyKeywordMatch = true };
    var st = new LiveState();
    ChangeDetector.Evaluate(only, st, LiveSnapshot.Offline, set, t0, FirstCheckMode.NotifyAll);
    Check("관심 게임만: 다른 게임 시작 → 없음", ChangeDetector.Evaluate(only, st, Live("LoL", "롤"), set, t0.AddMinutes(1), FirstCheckMode.NotifyAll) == null);
    Check("관심 게임만: 관심 게임 변경 → 알림",
        ChangeDetector.Evaluate(only, st, Live("Valorant", "발로란트"), set, t0.AddMinutes(2), FirstCheckMode.NotifyAll) is { IsKeywordMatch: true });

    var muted = new Streamer { ChannelId = "e", Name = "E", Muted = true };
    st = new LiveState();
    ChangeDetector.Evaluate(muted, st, LiveSnapshot.Offline, set, t0, FirstCheckMode.NotifyAll);
    Check("알림 끔 → 없음", ChangeDetector.Evaluate(muted, st, Live("Valorant", "발로란트"), set, t0.AddMinutes(1), FirstCheckMode.NotifyAll) == null);

    var noCat = new Streamer { ChannelId = "f", Name = "F", NotifyCategoryChange = false };
    st = new LiveState();
    ChangeDetector.Evaluate(noCat, st, Live("LoL", "롤"), set, t0, FirstCheckMode.Silent);
    Check("게임 변경 알림 끔 → 일반 게임 변경 없음",
        ChangeDetector.Evaluate(noCat, st, Live("talk", "talk"), set, t0.AddMinutes(1), FirstCheckMode.NotifyAll) == null);
    Check("게임 변경 알림 끔이어도 관심 게임은 ★ 알림",
        ChangeDetector.Evaluate(noCat, st, Live("Valorant", "발로란트"), set, t0.AddMinutes(2), FirstCheckMode.NotifyAll) is { Kind: AlertKind.KeywordOnly });
}

// ───────── API 응답 파싱 ─────────
Section("API 응답 파싱");
var liveJson = """
{"code":200,"message":null,"content":{"liveTitle":"솔랭 다이아 가자","status":"OPEN","concurrentUserCount":5321,
 "accumulateCount":10000,"paidPromotion":false,"adult":false,"chatChannelId":"N1abcd","categoryType":"GAME",
 "liveCategory":"League_of_Legends","liveCategoryValue":"리그 오브 레전드","tags":["롤","솔랭",""],
 "livePollingStatusJson":"{}","faultStatus":null}}
""";
var snap = ChzzkApi.ParseLiveStatus(liveJson);
Check("방송 중", snap?.IsLive == true);
Check("카테고리", snap?.CategoryId == "League_of_Legends" && snap.CategoryName == "리그 오브 레전드");
Check("태그 (빈 값 제외)", snap?.Tags.SequenceEqual(new[] { "롤", "솔랭" }) == true);
Check("시청자", snap?.Viewers == 5321);
Check("제목", snap?.Title == "솔랭 다이아 가자");

var closeJson = """{"code":200,"message":null,"content":{"liveTitle":"","status":"CLOSE","concurrentUserCount":0,"liveCategory":null,"liveCategoryValue":"","tags":null}}""";
Check("오프라인", ChzzkApi.ParseLiveStatus(closeJson) is { IsLive: false });
Check("content null → 오프라인", ChzzkApi.ParseLiveStatus("""{"code":200,"message":null,"content":null}""") is { IsLive: false });
Check("오류 코드 → null", ChzzkApi.ParseLiveStatus("""{"code":500,"message":"err","content":null}""") == null);

var detail = ChzzkApi.ParseLiveDetail("""{"code":200,"content":{"openDate":"2026-11-23 19:58:01","liveImageUrl":"https://x/live/{type}.jpg"}}""");
Check("시작 시각", detail?.OpenDate == new DateTime(2026, 11, 23, 19, 58, 1));
Check("썸네일 크기 치환", detail?.ThumbnailUrl == "https://x/live/480.jpg");

var search = ChzzkApi.ParseSearch("""
{"code":200,"content":{"size":2,"page":{"next":{"offset":2}},"data":[
 {"channel":{"channelId":"aaaa","channelName":"가나다","channelImageUrl":"https://img/1.png","verifiedMark":true,"followerCount":1500,"openLive":true}},
 {"channel":{"channelId":"bbbb","channelName":"라마바","channelImageUrl":null,"verifiedMark":false,"followerCount":3,"openLive":false}}]}}
""");
Check("검색 2개", search.Count == 2);
Check("검색 내용", search[0] is { ChannelId: "aaaa", Name: "가나다", Followers: 1500, IsLive: true, Verified: true } && search[1].ImageUrl == null);

var ch = ChzzkApi.ParseChannel("""{"code":200,"content":{"channelId":"cccc","channelName":"채널","channelImageUrl":"","followerCount":10,"openLive":false}}""");
Check("채널 정보", ch is { ChannelId: "cccc", Name: "채널", ImageUrl: null });
Check("없는 채널", ChzzkApi.ParseChannel("""{"code":200,"content":{"channelId":null}}""") == null);

Console.WriteLine();
Console.WriteLine(failed == 0 ? $"모든 테스트 통과 ({passed}개)" : $"실패 {failed}개 / 통과 {passed}개");
return failed == 0 ? 0 : 1;
