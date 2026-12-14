using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using Sinnoh.Ai;
using Sinnoh.Data;
using Sinnoh.Net;
using Sinnoh.Rules.Session;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sinnoh.Tests.PlayMode
{
    /// <summary>
    /// plan M7 「Net ② 인터넷 방 · 방 목록」의 NGO 몫(02 §2-1 · §2-5 · §3-1 · §6-3, 결정 92 · 95).
    /// 관문 시험: 가짜 Relay 참가 실패(망·UGS 없음) · 앱 종료를 미뤄 닫힘 이유가 손님에게 닿음 · runInBackground.
    /// 실제 UGS(익명 로그인 · Relay · Lobby)는 [Explicit][Category("Online")] — 관문 밖에서 손으로 한 번(Unity Services는 Play 모드에서만 초기화된다).
    /// 같은 프로세스라 방장·손님이 같은 익명 플레이어다(isekai OnlineRelayTests와 같음). 만든 방·로비는 시험 끝에 지운다.
    /// </summary>
    public sealed partial class NetLoopTests
    {
        [UnityTest, NUnit.Framework.Timeout(30000)]
        public IEnumerator M7_Relay손님_참가가실패하면Failed_코드없음은NET_RELAY_CODE_서버실패NET_RELAY_AUTH는직접연결안내()
        {
            foreach (var code in new[] { OnlineFail.RelayCode, OnlineFail.RelayAuth })
            {
                var r = NewRunner("RelayGuest-" + code);
                var c = new NetClientSession(r.GetComponent<NetworkManager>());
                r.Session = c;
                string asked = null;
                c.FakeRelayJoin((joinCode, fail) => { asked = joinCode; fail(code); });
                Assert.IsTrue(JoinTarget.TryParse("q7k2mz", out var target));
                Assert.IsTrue(c.Connect(target, Hi("relay-" + code)), "참가 시도는 시작된다(결과는 Status)");
                Assert.AreEqual("Q7K2MZ", asked, "참가 코드로 참가(대문자로)");
                Assert.AreEqual((NetStatus.Failed, code, 1), (c.Status, c.FailCode, c.RelayTries));
                Assert.AreEqual(code == OnlineFail.RelayAuth, OnlineFail.SuggestDirect(c.FailCode), "Unity 서버 실패면 [직접 연결] 안내(결정 92)");
                Assert.IsFalse(r.GetComponent<NetworkManager>().IsListening, "NGO를 시작하지 않았다");
                yield return null;
            }
        }

        [UnityTest, NUnit.Framework.Timeout(60000)]
        public IEnumerator M7_앱종료_방장이끝내면종료를미루고방을닫아_손님은끊김보다닫힘이유를받은뒤끝난다_러너가있으면runInBackground()
        {
            const ushort port = 47796;
            var host = OpenHost(port, Cfg("net-quit", 3), new VClock());
            var g1 = Join(port, Hi("g1"), "Guest1");
            yield return Until(() => g1.Status == NetStatus.Connected && Members(host.Local.Room) == 2, 15, "손님 접속");
            Assert.IsTrue(Application.runInBackground, "러너가 켜져 있는 동안 창이 포커스를 잃어도 프레임이 돈다");

            var hr = runners.First(x => ReferenceEquals(x.Session, host));
            var gr = runners.First(x => ReferenceEquals(x.Session, g1));
            Assert.IsTrue(gr.HoldQuit(), "손님은 막지 않는다");
            Assert.IsFalse(hr.HoldQuit(), "방장이 끝내면 종료를 한 번 미룬다");
            Assert.AreEqual(RoomPhase.Closed, host.Host.Phase, "방을 닫았다(마지막 쓰기 · E_HOST_CLOSED)");
            Assert.IsTrue(hr.QuitPending && host.ShuttingDown, "NGO 유예 동안 기다린다");
            Assert.IsFalse(hr.HoldQuit(), "기다리는 동안 다시 불러도 미룬다");
            var watch = Stopwatch.StartNew();
            yield return Until(() => g1.Status == NetStatus.Failed, 10, "손님 끊김");
            Assert.AreEqual(NetCode.HostClosed, g1.FailCode, "끊김(NET_LOST)이 아니라 닫힘 이유");
            yield return Until(() => !hr.QuitPending, 5, "유예가 끝나면 다시 끝낸다");
            Assert.Less(watch.ElapsedMilliseconds, NetRunner.QuitWaitMs + 1000, "늦어도 3초");
            Assert.IsTrue(hr.HoldQuit(), "그 뒤에는 막지 않는다");
        }

        // ── 실제 UGS(관문 밖) ──

        const string OnlineProfile = "sinnoh-online-test";

        [UnityTest, Explicit("인터넷·UGS 필요"), Category("Online"), NUnit.Framework.Timeout(90000)]
        public IEnumerator M7_Online_익명로그인_Relay할당_참가코드로참가_둘다wss()
        {
            UgsBoot.ProfileOverride = OnlineProfile;
            var watch = Stopwatch.StartNew();
            var task = RelayLink.ProbeAsync(InternetRoom.MaxConnections(6));
            yield return Wait(task, 60, "Relay 확인");
            var (code, region, ms) = task.Result;
            Assert.IsTrue(JoinTarget.IsCode(code), "참가 코드 6자: " + code);
            Report($"[M7 Online] 익명 로그인 → Relay 할당 → 코드 {code} → 참가: 지역 {region} · {ms} ms(로그인 포함 {watch.ElapsedMilliseconds} ms) · 플레이어 {UgsBoot.PlayerId}");
        }

        [UnityTest, Explicit("인터넷·UGS 필요"), Category("Online"), NUnit.Framework.Timeout(180000)]
        public IEnumerator M7_Online_공개방은목록에떠서골라Relay로들어가고_하트비트_인원갱신_비공개는목록에없고_닫으면지운다()
        {
            UgsBoot.ProfileOverride = OnlineProfile;
            var watch = Stopwatch.StartNew();
            var stamp = RoomListingModel.Stamp(Hi("own"));

            var hr = NewRunner("OnlineHost");
            var host = hr.OpenHost(hr.GetComponent<NetworkManager>(), LoadCtx(), Cfg("online-pub", 6), Hi("own"));
            var net = hr.OpenInternet(host, new ListingOptions { HostName = "sinnoh-test", Stamp = stamp });
            yield return Until(() => net.State != InternetRoom.Phase.Starting, 60, "인터넷 방 열기");
            Assert.AreEqual(InternetRoom.Phase.Ready, net.State, "Relay로 열려야 한다: " + net.FailCode);
            Assert.AreEqual(NetStatus.Connected, host.Local.Status);
            long open = watch.ElapsedMilliseconds;
            yield return Until(() => net.Listing.Published || net.ListFail != null, 30, "목록에 올리기");
            Assert.IsTrue(net.Listing.Published, "Lobby 만들기: " + net.ListFail);
            long listed = watch.ElapsedMilliseconds;

            var box = new QueryBox();
            yield return Browse(stamp, box, "목록 조회");
            var q = box.Q;
            var row = q.Rooms.FirstOrDefault(x => x.JoinCode == net.JoinCode);
            Assert.IsNotNull(row, $"공개 방이 목록에 뜬다(코드 {net.JoinCode}, 받은 줄 {q.Rooms.Count})");
            Assert.IsTrue(row.Joinable(stamp));
            Assert.AreEqual((1, 6, "own"), (row.Members, row.Seats, row.Host), "방 이름 = 1번 자리(방장) 닉네임");

            var guest = Join(JoinTarget.Relay(row.JoinCode), Hi("g1"), "OnlineGuest");
            yield return Until(() => guest.Status != NetStatus.Connecting, 45, "Relay 참가");
            Assert.AreEqual(NetStatus.Connected, guest.Status, "골라서 Relay(wss)로 들어간다: " + guest.FailCode);
            yield return Until(() => Members(host.Local.Room) == 2 && Members(guest.Room) == 2, 15, "로비 2칸");
            long joined = watch.ElapsedMilliseconds;

            yield return Until(() => net.Listing.Beats >= 1 && net.Listing.Idle, 30, "하트비트");
            Assert.IsTrue(net.Listing.Published, "하트비트 뒤에도 목록에 있다: " + net.ListFail);
            yield return Browse(stamp, box, "다시 조회");
            Assert.AreEqual(2, box.Q.Rooms.FirstOrDefault(x => x.JoinCode == net.JoinCode)?.Members, "인원 갱신");

            var pr = NewRunner("OnlinePrivate");
            var hidden = pr.OpenHost(pr.GetComponent<NetworkManager>(), LoadCtx(), Cfg("online-priv", 3), Hi("own"));
            var privateNet = pr.OpenInternet(hidden, new ListingOptions { Public = false, Stamp = stamp });
            yield return Until(() => privateNet.State != InternetRoom.Phase.Starting, 60, "비공개 방 열기");
            Assert.AreEqual(InternetRoom.Phase.Ready, privateNet.State, privateNet.FailCode);
            yield return Browse(stamp, box, "비공개 뒤 조회");
            Assert.IsTrue(box.Q.Rooms.Any(x => x.JoinCode == net.JoinCode), "공개 방은 그대로 있다(조회가 됐다)");
            Assert.IsFalse(box.Q.Rooms.Any(x => x.JoinCode == privateNet.JoinCode), "비공개 방은 목록에 없다");
            Assert.IsNull(privateNet.Listing);
            var guest2 = Join(JoinTarget.Relay(privateNet.JoinCode), Hi("g2"), "PrivateGuest");
            yield return Until(() => guest2.Status != NetStatus.Connecting, 45, "비공개 방 코드로 참가");
            Assert.AreEqual(NetStatus.Connected, guest2.Status, "비공개 방은 코드로 들어간다: " + guest2.FailCode);
            hidden.Close();

            host.Close();
            yield return Until(() => net.State == InternetRoom.Phase.Closed && net.Listing.Deleted, 30, "닫으면 지운다");
            yield return Browse(stamp, box, "닫은 뒤 조회");
            Assert.IsFalse(box.Q.Rooms.Any(x => x.Id == row.Id), "닫은 방은 목록에 없다");
            Report($"[M7 Online] 인터넷 방: 지역 {RelayLink.LastRegion} · 열기 {open} ms · 목록 올리기 {listed} ms · 조회 → Relay 참가 → 로비 2칸 {joined} ms · 하트비트 {net.Listing.Beats} · 갱신 {net.Listing.Updates} · 비공개 방 목록에 없음·코드로 들어감 · 닫고 지움 {watch.ElapsedMilliseconds} ms");
        }

        /// <summary>
        /// 결정 219(isekai D142 시험을 옮김): 실제 Relay(wss)로 방장 + 손님 셋이 4인 판을 띄엄띄엄 오래 둔다 — 손님 연결이 끊기면 안 된다.
        /// Unity Transport 6.6.0 TLSLayer가 해독 버퍼(2944바이트)를 넘는 TLS 레코드의 남은 암호문을 버려 손님이 조용히 멈추고 30초 뒤 끊기던 결함의 확인(Packages/com.unity.transport/SINNOH-PATCH.md).
        /// 길이는 환경 변수 SINNOH_SOAK_MIN(분, 기본 3). 몰아 두기(0.5–8초 — 봇이 답하고 방의 가짜 시각이 연출 멈춤을 건너뛰어 <see cref="Drive"/>처럼 빨리 나아간다)와 쉬기(0.3–35초 — 아무도 두지 않음)를 번갈아 한다.
        /// 고른 이름(ASCII): <c>-testFilter "NetLoopTests\.M7_Online_RelaySoak"</c>.
        /// </summary>
        [UnityTest, Explicit("인터넷·UGS 필요 — Relay wss 끊김 확인(SINNOH_SOAK_MIN)"), Category("Online"), NUnit.Framework.Timeout(int.MaxValue)]
        public IEnumerator M7_Online_RelaySoak_방장과손님3이띄엄띄엄오래두어도_손님끊김0_TLS넘침로그0()
        {
            LogAssert.ignoreFailingMessages = true;
            UgsBoot.ProfileOverride = OnlineProfile;
            float minutes = float.TryParse(Environment.GetEnvironmentVariable("SINNOH_SOAK_MIN"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mm) && mm > 0 ? mm : 3f;
            var netLines = new List<string>();
            int tlsLogs = 0, queueLogs = 0;
            // Transport의 받기 작업(Burst job)이 남긴 로그는 주 스레드 밖에서 온다 — Threaded로 받는다
            Application.LogCallback tap = (m, s, ty) =>
            {
                if (m == null) return;
                lock (netLines)
                {
                    if (m.IndexOf("TLS decrypt buffer", StringComparison.Ordinal) >= 0) tlsLogs++;
                    if (m.IndexOf("queue", StringComparison.OrdinalIgnoreCase) >= 0 && m.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0) queueLogs++;
                    if (m.StartsWith("[Net]") || m.IndexOf("Relay", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("Transport", StringComparison.OrdinalIgnoreCase) >= 0)
                        netLines.Add(ty + ": " + m);
                }
            };
            Application.logMessageReceivedThreaded += tap;
            try
            {
                var vc = new VClock();
                var hr = NewRunner("SoakHost");
                hr.Clock = () => vc.Now;
                var host = hr.OpenHost(hr.GetComponent<NetworkManager>(), LoadCtx(), Cfg("relay-soak", 4), Hi("own"));
                var net = hr.OpenInternet(host, new ListingOptions { Public = false });
                yield return Until(() => net.State != InternetRoom.Phase.Starting, 60, "Relay로 방 열기");
                Assert.AreEqual(InternetRoom.Phase.Ready, net.State, "Relay로 열려야 한다: " + net.FailCode);

                var guests = new List<NetClientSession>();
                for (int i = 1; i <= 3; i++)
                {
                    var g = Join(JoinTarget.Relay(net.JoinCode), Hi("g" + i), "SoakGuest" + i);
                    guests.Add(g);
                    int members = i + 1;
                    yield return Until(() => g.Status == NetStatus.Connected && Members(host.Local.Room) == members, 45, $"손님 {i} Relay 접속({g.Status} {g.FailCode})");
                }
                foreach (var g in guests) g.Send(new SetReady { Ready = true });
                yield return Until(() => host.Local.Room.CanStart, 10, "시작 가능");
                host.Send(new StartGame());
                var bots = new List<Bot> { new Bot(host.Local, host.Send, new SoloPilot()) };
                foreach (var g in guests) bots.Add(new Bot(g, g.Send, new SoloPilot()));
                yield return Until(() => bots.All(b => b.Session.View != null), 30, "첫 스냅샷");

                float[] pauses = { 0.3f, 2f, 0.3f, 5f, 1f, 12f, 0.3f, 3f, 35f, 0.5f, 8f, 20f };
                float[] bursts = { 2f, 0.5f, 4f, 1f, 8f, 1.5f, 3f };
                int turn = 0, drops = 0, rests = 0, idle = 0, last = -1;
                bool busy = true;
                var was = guests.Select(g => g.Status).ToList();
                var dropLog = new List<string>();
                var watch = Stopwatch.StartNew();
                float until = Time.realtimeSinceStartup + minutes * 60f, phaseEnd = Time.realtimeSinceStartup + bursts[0], nextNote = Time.realtimeSinceStartup + 60;
                while (Time.realtimeSinceStartup < until)
                {
                    for (int i = 0; i < guests.Count; i++)
                    {
                        var st = guests[i].Status;
                        if (st == was[i]) continue;
                        string line = $"{DateTime.Now:HH:mm:ss.fff} 손님{i + 1} {was[i]} → {st} {guests[i].FailCode} (경과 {watch.Elapsed.TotalSeconds:F0}초, 명령 {host.Host.Game.CommandCount})";
                        if (was[i] == NetStatus.Connected) drops++;
                        dropLog.Add(line);
                        Report("[Relay soak] " + line);
                        was[i] = st;
                    }
                    if (host.Local.Status != NetStatus.Connected) { dropLog.Add($"{DateTime.Now:HH:mm:ss.fff} 방장 자리 {host.Local.Status} {host.Local.FailCode}"); break; }
                    float now = Time.realtimeSinceStartup;
                    if (now >= phaseEnd)
                    {
                        busy = !busy;
                        if (busy) phaseEnd = now + bursts[++turn % bursts.Length];
                        else { phaseEnd = now + pauses[turn % pauses.Length]; rests++; }
                    }
                    if (busy)
                    {
                        // 몰아 두기 — Drive와 같은 한 걸음(봇이 답하고, AI 셈 중이 아니면 연출 멈춤 · 정해진 일까지 가짜 시각을 옮긴다)
                        bool acted = false;
                        if (host.Host.Phase == RoomPhase.InGame) foreach (var b in bots) acted |= b.Step();
                        if (!host.Host.AwaitingAi)
                        {
                            long hold = 0;
                            for (int s = 0; s < host.Host.SeatCount; s++) hold = Math.Max(hold, host.Host.HoldLeftMs(s));
                            vc.Now = Math.Max(vc.Now + 1 + hold, host.Host.AnimEndMs);
                            int n = host.Host.Game?.CommandCount ?? 0;
                            idle = acted || n != last ? 0 : idle + 1;
                            last = n;
                            if (idle >= 3)
                            {
                                long next = host.Host.NextEventMs;
                                if (next != long.MaxValue && next > vc.Now) vc.Now = next;
                                idle = 0;
                            }
                        }
                    }
                    if (Time.realtimeSinceStartup >= nextNote)
                    {
                        nextNote += 60;
                        UnityEngine.Debug.Log($"[Relay soak] {watch.Elapsed.TotalMinutes:F0}분: 끊김 {drops} · 명령 {host.Host.Game.CommandCount} · 답 {bots.Sum(b => b.Sent)} · TLS 로그 {tlsLogs} · 손님 1에게 {host.Link.BytesTo(ConnOf(host, 1)) / 1024} KiB · 가장 큰 델타 {host.Link.MaxDeltaBytes} B");
                    }
                    yield return null;
                }
                string[] lines;
                int tls, queue;   // 아래 Report가 다시 로그로 들어오기 전에 센다
                lock (netLines) { lines = netLines.ToArray(); tls = tlsLogs; queue = queueLogs; }
                Report($"[Relay soak] {watch.Elapsed.TotalMinutes:F1}분 · 지역 {RelayLink.LastRegion}: 손님 끊김 {drops} · TLS 로그 {tls} · 큐 넘침 로그 {queue} · 명령 {host.Host.Game.CommandCount}({host.Host.Phase}) · 답 {bots.Sum(b => b.Sent)}(쉼 {rests}번) · " +
                       $"가장 큰 스냅샷 {host.Link.MaxSnapshotBytes} B · 델타 {host.Link.MaxDeltaBytes} B · 손님 1에게 {host.Link.BytesTo(ConnOf(host, 1)) / 1024} KiB\n" +
                       string.Join("\n", dropLog) + "\n-- Net 줄 " + lines.Length + " --\n" + string.Join("\n", lines.Take(80)));
                Assert.AreEqual(0, drops, "Relay 손님 끊김 " + drops + "번:\n" + string.Join("\n", dropLog.Take(20)));
                Assert.AreEqual(0, tls, "TLS 해독 버퍼 로그(넘침 · 버림)");
                Assert.AreEqual(0, queue, "전송 큐 넘침 로그");
            }
            finally { Application.logMessageReceivedThreaded -= tap; }
        }

        sealed class QueryBox
        {
            public ListingQuery Q;
        }

        // 방 목록 조회 — UGS Lobby 조회는 요청 빈도 한도가 있어(11-18 실측 RateLimited) 1.5초 뒤 세 번까지 다시 한다
        static IEnumerator Browse(string stamp, QueryBox box, string what)
        {
            for (int i = 0; i < 4; i++)
            {
                if (i > 0)
                {
                    float t = Time.realtimeSinceStartup + 1.5f;
                    while (Time.realtimeSinceStartup < t) yield return null;
                }
                box.Q = null;
                RoomListing.Browse(stamp, x => box.Q = x);
                yield return Until(() => box.Q != null, 30, what);
                if (box.Q.Ok) yield break;
            }
            Assert.Fail(what + " 실패: " + box.Q.FailCode);
        }

        static IEnumerator Wait(Task task, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!task.IsCompleted)
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("시간 초과: " + what);
                yield return null;
            }
            if (task.IsFaulted) Assert.Fail(what + " 실패: " + task.Exception?.GetBaseException());
        }
    }
}
