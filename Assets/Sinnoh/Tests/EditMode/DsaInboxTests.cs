using NUnit.Framework;
using Sinnoh.Data;

namespace Sinnoh.Tests.EditMode
{
    /// <summary>Unity 계정 알림(DSA — 결정 220) 편지함의 셈: 새 알림인가 · 쌓기(읽은 것 · 겹친 것 빼기, 만든 순서) · [확인]의 읽은 시각 · 정지 · 차단 알림.</summary>
    public sealed class DsaInboxTests
    {
        static DsaNotice N(string id, string at, string message = "msg") => new DsaNotice { Id = id, CaseId = "case-" + id, Message = message, PlayerId = "p1", ProjectId = "proj", CreatedAt = at };

        static DsaInbox Box(string read, out System.Func<string> saved)
        {
            string value = read;
            saved = () => value;
            return new DsaInbox(() => value, v => value = v);
        }

        [Test]
        public void M10_결정220_새알림은마지막알림시각이읽은시각보다뒤일때만()
        {
            var empty = Box(null, out _);
            Assert.That(empty.Due(null), Is.False, "마지막 알림 시각이 없으면 받지 않는다");
            Assert.That(empty.Due(""), Is.False);
            Assert.That(empty.Due("abc"), Is.False, "수가 아니면 받지 않는다");
            Assert.That(empty.Due("1794000000000"), Is.True, "읽은 적이 없으면 받는다");

            var read = Box("1794000000000", out _);
            Assert.That(read.Due("1794000000000"), Is.False, "같은 시각 = 이미 읽음");
            Assert.That(read.Due("1793999999999"), Is.False);
            Assert.That(read.Due("1794000000001"), Is.True, "그 뒤 = 새 알림");
            Assert.That(Box("garbage", out _).Due("5"), Is.True, "저장값이 망가졌으면 받는다");
        }

        [Test]
        public void M10_결정220_읽은것과겹친것은빼고만든순서로쌓고_확인하면읽은시각은큰쪽()
        {
            var box = Box("200", out var saved);
            Assert.That(box.Offer(new[] { N("c", "400"), N("old", "150"), N("a", "300"), N("same", "200"), N("blank", "500", " ") }), Is.EqualTo(2), "읽은 시각 이전 · 같은 것 · 글 없는 것은 뺀다");
            Assert.That(box.Offer(new[] { N("a", "300") }), Is.EqualTo(0), "이미 쌓인 것은 다시 넣지 않는다");
            Assert.That(box.Count, Is.EqualTo(2));
            Assert.That(box.Current.Id, Is.EqualTo("a"), "만든 순서로");

            Assert.That(box.Dismiss(), Is.True);
            Assert.That(saved(), Is.EqualTo("300"));
            Assert.That(box.Current.Id, Is.EqualTo("c"));
            Assert.That(box.Dismiss(), Is.True);
            Assert.That(saved(), Is.EqualTo("400"));
            Assert.That(box.Current, Is.Null);
            Assert.That(box.Dismiss(), Is.False, "빈 편지함");

            Assert.That(box.Offer(new[] { N("c2", "350") }), Is.EqualTo(0), "읽은 시각(400) 이전에 만든 것은 넣지 않는다");
            Assert.That(box.Offer(new[] { N("x", "not-a-number") }), Is.EqualTo(1), "시각을 못 읽는 알림은 보인다");
            Assert.That(box.Dismiss(), Is.True);
            Assert.That(saved(), Is.EqualTo("400"), "못 읽는 시각은 읽은 시각을 바꾸지 않는다");

            Assert.That(DsaInbox.Later(null, "7"), Is.EqualTo("7"));
            Assert.That(DsaInbox.Later("9", "7"), Is.EqualTo("9"));
            Assert.That(DsaInbox.Later("9", null), Is.EqualTo("9"));
        }

        [Test]
        public void M10_결정220_정지로거부된알림은읽었어도보이고_같은실행에서확인한것은다시안뜬다()
        {
            var box = Box("900", out var saved);
            var ban = N("ban", "800", "Your account was suspended.");
            Assert.That(box.Offer(new[] { ban }), Is.EqualTo(0), "로그인 성공 뒤의 받기라면 읽은 알림은 뺀다");
            Assert.That(box.Offer(new[] { ban }, blocked: true), Is.EqualTo(1), "로그인이 거부되며 온 알림은 읽었어도 보인다");
            Assert.That(box.Offer(new[] { ban }, blocked: true), Is.EqualTo(0), "떠 있는 것은 다시 넣지 않는다");
            Assert.That(box.Dismiss(), Is.True);
            Assert.That(saved(), Is.EqualTo("900"), "읽은 시각은 큰 쪽 그대로");
            Assert.That(box.Offer(new[] { ban }, blocked: true), Is.EqualTo(0), "같은 실행에서 [확인]한 알림은 거부가 되풀이돼도 다시 띄우지 않는다");

            var fresh = Box("900", out _);
            Assert.That(fresh.Offer(new[] { ban }, blocked: true), Is.EqualTo(1), "다음 실행(새 편지함)의 거부에서는 다시 보인다");
            Assert.That(DsaInbox.InMemory().Due("1"), Is.True);
        }
    }
}
