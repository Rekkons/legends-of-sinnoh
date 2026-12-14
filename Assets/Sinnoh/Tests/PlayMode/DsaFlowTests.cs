using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using Sinnoh.Client;
using Sinnoh.Data;
using Sinnoh.Net;
using Sinnoh.Rules.Session;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Sinnoh.Tests.PlayMode
{
    /// <summary>
    /// Unity 계정 알림(DSA — 결정 220)을 화면 흐름으로: 로그인 길(<see cref="UgsBoot.CheckNoticesAsync"/> — 서버 대신 가짜 받기)이 넣은 알림이 어느 화면 위에서든 맨 위 창으로 뜨고,
    /// [확인]마다 읽은 시각을 적고 다음 알림 · 다시 뜨지 않음 · Esc로 닫히지 않음 · 받기 실패는 삼킴, 정지 · 차단 알림은 방 실패 화면 위에 뜨고 방 화면 · 판을 막지 않는다.
    /// 읽은 시각은 에디터 흐름의 실행 동안만 쥐는 값(실제 PlayerPrefs를 건드리지 않는다).
    /// </summary>
    public sealed class DsaFlowTests
    {
        const int W = 1920, H = 1080;
        ScreenBoot boot;
        GameFlow flow;
        RenderTexture rt;
        readonly List<string> errors = new List<string>();

        void Grab(string msg, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(type + ": " + msg);
        }

        [TearDown]
        public void Shut()
        {
            Application.logMessageReceived -= Grab;
            var b = UnityEngine.Object.FindAnyObjectByType<ScreenBoot>();
            if (b != null && b.Root != null) b.Root.SetTarget(null);
            if (rt != null)
            {
                rt.Release();
                rt = null;
            }
        }

        IEnumerator Boot()
        {
            errors.Clear();
            Application.logMessageReceived += Grab;
            yield return SceneManager.LoadSceneAsync("Board", LoadSceneMode.Single);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                boot = UnityEngine.Object.FindAnyObjectByType<ScreenBoot>();
                if (boot != null && boot.Root != null && boot.Root.Stage.Root != null) break;
            }
            Assert.That(boot, Is.Not.Null, "씬에 ScreenBoot 없음");
            Assert.That(boot.Root, Is.Not.Null, "화면 뿌리 없음(Gen 글꼴·창틀 — rebuild-all)");
            flow = boot.Flow;
            boot.PointerFromMouse = false;
            rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            boot.Root.SetTarget(rt);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(UgsBoot.Dsa, Is.SameAs(flow.Dsa), "ScreenBoot가 로그인 길에 이 흐름의 편지함을 건다");
            Assert.That(flow.SoundPrefs, Is.Not.InstanceOf<StoredSoundPrefs>(), "에디터 흐름의 읽은 시각은 실행 동안만(실제 PlayerPrefs 아님)");
        }

        static DsaNotice N(string id, string at, string message) => new DsaNotice { Id = id, CaseId = "case-" + id, Message = message, PlayerId = "player-" + id, ProjectId = "proj", CreatedAt = at };

        static readonly System.Reflection.MethodInfo ClickInvoke = typeof(Clickable).GetMethod("Invoke", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, new[] { typeof(EventBase) }, null);

        static void Click(VisualElement e)
        {
            var button = (Button)e;
            Assert.That(ClickInvoke, Is.Not.Null, "Clickable.Invoke(EventBase)를 찾지 못했다(Unity 판이 바뀌었다)");
            using (var click = ClickEvent.GetPooled())
            {
                click.target = button;
                ClickInvoke.Invoke(button.clickable, new object[] { click });
            }
        }

        static IEnumerator Wait(Task task)
        {
            for (int i = 0; i < 200 && !task.IsCompleted; i++) yield return null;
            Assert.That(task.IsCompleted, Is.True, "알림 확인이 끝나지 않았다");
            Assert.That(task.IsFaulted, Is.False, "알림 확인이 밖으로 던졌다");
        }

        VisualElement Root => flow.Stage.Root;

        // 창이 떠 있고 뿌리의 맨 끝(툴팁 · 방 층 위)이며 그 알림의 글 · 사건 번호 · 플레이어 ID를 싣는다
        void AssertShown(DsaNotice n)
        {
            Assert.That(flow.DsaUp, Is.True, "알림 창이 떠 있다: " + n.Id);
            var box = Root.Q("dsa-notice");
            Assert.That(Root.IndexOf(box), Is.EqualTo(Root.childCount - 1), "알림 창은 문서 뿌리의 맨 끝");
            var message = Root.Q<Label>("dsa-notice-message");
            Assert.That(message.text, Is.EqualTo(n.Message), "Unity가 보낸 글 그대로");
            Assert.That(message.enableRichText, Is.False, "서식 태그를 해석하지 않는다");
            Assert.That(message.selection.isSelectable, Is.True, "글을 골라 복사할 수 있다");
            Assert.That(Root.Q<Label>("dsa-notice-case").text, Does.Contain(n.CaseId));
            Assert.That(Root.Q<Label>("dsa-notice-player").text, Does.Contain(n.PlayerId));
        }

        [UnityTest]
        public IEnumerator M10_결정220_로그인뒤새알림은맨위창으로차례로뜨고_확인하면읽은시각을적고다시안뜨고_Esc로안닫히고_받기실패는삼킨다_에러로그0()
        {
            yield return Boot();
            flow.OpenTitle(TitleScreen.Solo);
            var title = flow.Stage.Current;
            Assert.That(title, Is.InstanceOf<TitleScreen>());

            var a = N("n1", "1794000000001", "We have taken action on your account. See https://unity.com/legal/digital-services-act for details.");
            var b = N("n2", "1794000000002", "<b>Second</b> notice — case details at https://example.invalid/a/very/long/path/that/keeps/going/and/going");
            int fetched = 0;
            Func<Task<IReadOnlyList<DsaNotice>>> fetch = () =>
            {
                fetched++;
                return Task.FromResult<IReadOnlyList<DsaNotice>>(new[] { b, a });
            };
            var check = UgsBoot.CheckNoticesAsync(flow.Dsa, "1794000000002", fetch);
            yield return Wait(check);
            Assert.That(check.Result, Is.EqualTo(2));
            flow.Tick(0);
            yield return null;
            AssertShown(a);   // 만든 순서
            Assert.That(flow.Stage.Current, Is.SameAs(title), "아래 화면은 그대로");

            Assert.That(flow.Escape(), Is.True);
            Assert.That(flow.DsaUp, Is.True, "Esc로는 닫지 않는다");
            Assert.That(flow.Stage.Current, Is.SameAs(title), "Esc가 아래 화면도 닫지 않는다");

            Click(Root.Q("dsa-notice-ok"));
            Assert.That(flow.SoundPrefs.DsaRead, Is.EqualTo("1794000000001"), "[확인] = 그 알림 시각까지 읽음");
            AssertShown(b);
            Assert.That(Root.Q<Label>("dsa-notice-message").text, Does.StartWith("<b>"), "태그도 글자 그대로");

            // 언어를 바꾸면 창 글도 그 언어로(Unity가 보낸 글은 그대로)
            flow.Lang = "en";
            flow.Tick(0);
            Assert.That(Root.Q<Label>("dsa-notice-head").text, Is.EqualTo("Unity Account Notice"));
            AssertShown(b);
            flow.Lang = "ko";
            flow.Tick(0);
            Assert.That(Root.Q<Label>("dsa-notice-head").text, Is.EqualTo("Unity 계정 알림"));

            Click(Root.Q("dsa-notice-ok"));
            Assert.That(flow.DsaUp, Is.False, "마지막 알림까지 읽음");
            Assert.That(Root.Q("dsa-notice"), Is.Null);
            Assert.That(flow.SoundPrefs.DsaRead, Is.EqualTo("1794000000002"));

            // 다시 로그인해도 같은 시각이면 받으러 가지 않는다
            check = UgsBoot.CheckNoticesAsync(flow.Dsa, "1794000000002", fetch);
            yield return Wait(check);
            Assert.That(check.Result, Is.EqualTo(0));
            Assert.That(fetched, Is.EqualTo(1), "새 알림이 없으면 받기를 부르지 않는다");

            // 받기가 실패해도 던지지 않는다(로그 한 줄 — 방 · 올리기를 막지 않는다)
            check = UgsBoot.CheckNoticesAsync(flow.Dsa, "1794000000009", () => throw new InvalidOperationException("오프라인(시험)"));
            yield return Wait(check);
            Assert.That(check.Result, Is.EqualTo(0));
            check = UgsBoot.CheckNoticesAsync(flow.Dsa, "1794000000009", () => Task.FromException<IReadOnlyList<DsaNotice>>(new InvalidOperationException("서버 오류(시험)")));
            yield return Wait(check);
            Assert.That(check.Result, Is.EqualTo(0));
            flow.Tick(0);
            Assert.That(flow.DsaUp, Is.False);
            Assert.That(UgsBoot.OfferBlocked(flow.Dsa, new OnlineError(OnlineFail.RelayAuth, new Exception("알림 없는 실패"))), Is.EqualTo(0), "알림이 실리지 않은 실패는 창이 없다");
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [UnityTest]
        public IEnumerator M10_결정220_정지알림은읽었어도방실패화면위에뜨고_확인뒤방화면은그대로_떠있는동안판은계속돈다_에러로그0()
        {
            yield return Boot();
            flow.SoundPrefs.DsaRead = "1794000000099";
            flow.OpenTitle();
            flow.Room.ShowFail(OnlineFail.RelayAuth, null, true);   // 로그인 거부 = 방 열기 실패(지금 처리 그대로)
            var room = flow.Stage.Current;
            Assert.That(Root.Q("room-create-to-direct"), Is.Not.Null, "실패 화면의 [직접 연결로]");

            var ban = N("ban", "1794000000050", "Your account has been suspended.");
            Assert.That(flow.Dsa.Offer(new[] { ban }, blocked: true), Is.EqualTo(1), "로그인 거부의 알림은 읽은 시각 이전 것도");
            flow.Tick(0);
            yield return null;
            AssertShown(ban);
            Assert.That(flow.Stage.Current, Is.SameAs(room));
            Click(Root.Q("dsa-notice-ok"));
            Assert.That(flow.DsaUp, Is.False);
            Assert.That(flow.SoundPrefs.DsaRead, Is.EqualTo("1794000000099"), "읽은 시각은 큰 쪽 그대로");
            Assert.That(flow.Stage.Current, Is.SameAs(room), "방 실패 화면은 그대로");
            Assert.That(Root.Q("room-create-to-direct"), Is.Not.Null);
            Assert.That(flow.Dsa.Offer(new[] { ban }, blocked: true), Is.EqualTo(0), "같은 실행에서 [확인]한 거부 알림은 다시 띄우지 않는다");

            // 판 위에서: 떠 있는 동안에도 판의 시계 · 연출은 돈다(창은 HUD 위 맨 끝)
            flow.OpenTitle();
            flow.StartSeats(new SoloSettings(), 2, 20261214, 7);
            for (int i = 0; i < 6; i++) yield return null;
            var later = N("later", "1794000000200", "A later notice.");
            Assert.That(flow.Dsa.Offer(new[] { later }), Is.EqualTo(1));
            flow.Tick(0);
            AssertShown(later);
            long before = flow.NowMs;
            flow.Skip(flow.OpeningMs);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(flow.NowMs, Is.GreaterThan(before), "판의 시각이 흐른다");
            Assert.That(flow.Hud, Is.Not.Null, "보드 HUD가 선다");
            flow.Tick(0);
            AssertShown(later);
            Click(Root.Q("dsa-notice-ok"));
            Assert.That(flow.DsaUp, Is.False);
            Assert.That(flow.SoundPrefs.DsaRead, Is.EqualTo("1794000000200"));
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }
    }
}
