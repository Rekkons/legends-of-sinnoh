using System;
using System.Collections.Generic;
using System.Globalization;

namespace Sinnoh.Data
{
    /// <summary>Unity Authentication이 보낸 DSA 알림 하나(결정 220 — SDK <c>Unity.Services.Authentication.Notification</c>을 엔진 무관 꼴로 옮긴 것). 글은 Unity가 보낸 그대로(번역하지 않는다).</summary>
    public sealed class DsaNotice
    {
        public string Id, CaseId, Message, PlayerId, ProjectId;

        /// <summary>만든 시각(유닉스 ms 글 — SDK 그대로). 읽지 못하면 <see cref="DsaInbox.Ms"/>가 null.</summary>
        public string CreatedAt;
    }

    /// <summary>
    /// DSA 알림 받은 편지함(결정 220, docs.unity.com/en-us/authentication/dsa-notifications): 로그인 뒤 「새 알림이 있나」(<see cref="Due"/> — SDK의 LastNotificationDate가 읽은 시각보다 큰가) ·
    /// 받은 알림을 차례로 쌓기(<see cref="Offer"/>) · 맨 앞 알림(<see cref="Current"/>)을 읽음으로 적기(<see cref="Dismiss"/> — 읽은 시각 = 그 알림의 CreatedAt과 저장값 중 큰 것).
    /// 읽은 시각은 부르는 쪽이 둘 곳을 준다(플레이어 = PlayerPrefs 키 하나 · 시험 · 에디터 = 실행하는 동안만). 로그인 길(Net — 다른 스레드일 수 있다)과 화면이 같이 쓰니 잠근다.
    /// </summary>
    public sealed class DsaInbox
    {
        readonly Func<string> readAt;
        readonly Action<string> setReadAt;
        readonly List<DsaNotice> queue = new List<DsaNotice>();
        readonly HashSet<string> seen = new HashSet<string>();   // 이번 실행에 [확인]한 알림 Id — 정지로 로그인이 되풀이 실패해도 같은 창을 또 띄우지 않는다
        readonly object gate = new object();

        public DsaInbox(Func<string> readAt, Action<string> setReadAt)
        {
            this.readAt = readAt ?? throw new ArgumentNullException(nameof(readAt));
            this.setReadAt = setReadAt ?? throw new ArgumentNullException(nameof(setReadAt));
        }

        /// <summary>실행하는 동안만 쥐는 편지함(시험 · 캡처 · 에디터).</summary>
        public static DsaInbox InMemory()
        {
            string value = null;
            return new DsaInbox(() => value, v => value = v);
        }

        /// <summary>유닉스 ms 글 → 수(비었거나 수가 아니면 null).</summary>
        public static long? Ms(string text) =>
            long.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : (long?)null;

        /// <summary>로그인이 알려 준 마지막 알림 시각(<paramref name="lastNotificationDate"/>)이 읽은 시각보다 뒤인가 — 그러면 알림을 받아 와야 한다. 마지막 시각이 없으면 아니다.</summary>
        public bool Due(string lastNotificationDate)
        {
            long? last = Ms(lastNotificationDate);
            if (last == null) return false;
            long? read = Ms(readAt());
            return read == null || last.Value > read.Value;
        }

        /// <summary>
        /// 받은 알림을 쌓는다(만든 순서대로). 읽은 시각 이전 것 · 이미 쌓인 것 · 이번 실행에 [확인]한 것은 뺀다.
        /// <paramref name="blocked"/> = 정지 · 차단으로 로그인이 거부되며 온 알림: 읽은 시각과 무관하게 보인다(로그인할 때마다 이유를 알려야 한다 — 이번 실행에 [확인]한 것만 뺀다). 더한 수.
        /// </summary>
        public int Offer(IEnumerable<DsaNotice> notices, bool blocked = false)
        {
            if (notices == null) return 0;
            int added = 0;
            lock (gate)
            {
                long? read = Ms(readAt());
                foreach (var n in notices)
                {
                    if (n == null || string.IsNullOrWhiteSpace(n.Message)) continue;
                    if (n.Id != null && seen.Contains(n.Id)) continue;
                    if (queue.Exists(q => Same(q, n))) continue;
                    long? at = Ms(n.CreatedAt);
                    if (!blocked && read != null && at != null && at.Value <= read.Value) continue;
                    queue.Add(n);
                    added++;
                }
                queue.Sort((a, b) => (Ms(a.CreatedAt) ?? long.MaxValue).CompareTo(Ms(b.CreatedAt) ?? long.MaxValue));
            }
            return added;
        }

        static bool Same(DsaNotice a, DsaNotice b) => a.Id != null ? a.Id == b.Id : b.Id == null && a.CreatedAt == b.CreatedAt && a.Message == b.Message;

        /// <summary>지금 보여 줄 알림(없으면 null).</summary>
        public DsaNotice Current
        {
            get
            {
                lock (gate) return queue.Count > 0 ? queue[0] : null;
            }
        }

        /// <summary>쌓인 알림 수.</summary>
        public int Count
        {
            get
            {
                lock (gate) return queue.Count;
            }
        }

        /// <summary>맨 앞 알림의 [확인]: 읽은 시각을 그 알림 시각과 저장값 중 큰 것으로 적고 뺀다. 알림이 없으면 false.</summary>
        public bool Dismiss()
        {
            lock (gate)
            {
                if (queue.Count == 0) return false;
                var n = queue[0];
                queue.RemoveAt(0);
                if (n.Id != null) seen.Add(n.Id);
                string next = Later(readAt(), n.CreatedAt);
                if (next != readAt()) setReadAt(next);
                return true;
            }
        }

        /// <summary>두 시각 글 중 뒤의 것(읽지 못하는 글은 없는 것으로 — 둘 다 없으면 <paramref name="saved"/> 그대로).</summary>
        public static string Later(string saved, string createdAt)
        {
            long? a = Ms(saved), b = Ms(createdAt);
            if (b == null) return saved;
            if (a == null || b.Value > a.Value) return b.Value.ToString(CultureInfo.InvariantCulture);
            return saved;
        }
    }
}
