using Rekkon.UiKit;
using Sinnoh.Data;
using UnityEngine.UIElements;

namespace Sinnoh.Client
{
    /// <summary>
    /// Unity 계정 알림(DSA — 결정 220): 로그인 길(<see cref="Sinnoh.Net.UgsBoot"/>)이 넣은 알림을 어느 화면 위에서든(타이틀 · 로비 · 방 판 · 배틀) 가운데 창 하나로 차례로 보인다.
    /// 창은 문서 뿌리의 맨 끝(툴팁 · 방 층 · 튜토리얼 층 위)에 붙고 뒤를 덮어 마우스를 막는다. 글은 Unity가 보낸 그대로(번역 · 서식 해석 없음 — 고를 수 있어 복사된다) + 사건 번호 · 플레이어 ID.
    /// [확인] = 읽음(<see cref="DsaInbox.Dismiss"/> — 읽은 시각 저장 <see cref="SoundPrefs.DsaRead"/>) → 다음 알림. Esc로는 닫지 않는다. 겉모양 [가정 plan §5 #826].
    /// 요소 이름: <c>dsa-notice</c>(+ <c>-panel</c> · <c>-head</c> · <c>-lead</c> · <c>-scroll</c> · <c>-message</c> · <c>-case</c> · <c>-player</c> · <c>-ok</c>).
    /// </summary>
    public sealed partial class GameFlow
    {
        /// <summary>DSA 알림 편지함(읽은 시각은 <see cref="SoundPrefs.DsaRead"/> — 플레이어 = PlayerPrefs, 에디터 · 시험 · 확인용 = 실행하는 동안만). ScreenBoot가 로그인 길에 건다.</summary>
        public DsaInbox Dsa { get; }

        VisualElement dsaBox;
        DsaNotice dsaShown;
        string dsaLang;

        /// <summary>DSA 알림 창이 떠 있나.</summary>
        public bool DsaUp => dsaBox != null && dsaBox.parent != null;

        /// <summary>창의 [확인]: 지금 알림을 읽음으로 적고 다음 알림(있으면)을 띄운다. 창이 없으면 false.</summary>
        public bool DismissDsa()
        {
            if (!DsaUp || !Dsa.Dismiss()) return false;
            ShowDsa();
            return true;
        }

        /// <summary>프레임마다(<see cref="Tick"/>): 편지함 맨 앞 알림을 창으로 — 없으면 걷고, 바뀌었거나 언어가 바뀌면 다시 만들고, 늘 뿌리의 맨 끝에 둔다.</summary>
        public void ShowDsa()
        {
            var root = Stage.Root;
            var n = Dsa.Current;
            if (root == null || n == null)
            {
                if (dsaBox != null) dsaBox.RemoveFromHierarchy();
                dsaBox = null;
                dsaShown = null;
                return;
            }
            if (dsaBox == null || !ReferenceEquals(n, dsaShown) || dsaLang != Stage.Lang)
            {
                dsaBox?.RemoveFromHierarchy();
                dsaBox = DsaWindow(n);
                dsaShown = n;
                dsaLang = Stage.Lang;
            }
            if (dsaBox.parent != root) root.Add(dsaBox);
            else if (root.IndexOf(dsaBox) != root.childCount - 1) dsaBox.BringToFront();
        }

        VisualElement DsaWindow(DsaNotice n)
        {
            var box = Put(null, new VisualElement(), "dsa-notice", "sn-notice");
            Put(box, new VisualElement(), null, "kit-scrim");
            var panel = Put(box, Kit.Panel(Stage.Skin), "dsa-notice-panel", "sn-notice-panel");
            panel.AddToClassList("sn-dsa-panel");
            Put(panel, Kit.Text(Stage.T("screen.dsa.title"), Kit.FTitle), "dsa-notice-head", "kit-title");
            Put(panel, Kit.Wrapped(Stage.T("screen.dsa.lead"), Kit.F2), "dsa-notice-lead", "kit-muted");
            var scroll = Put(panel, new ScrollView(ScrollViewMode.Vertical), "dsa-notice-scroll", "sn-dsa-scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            var message = Put(scroll, Kit.Text(n.Message, Kit.F2), "dsa-notice-message", "kit-wrap");   // Kit.Wrapped가 아니다 — 낱말 잇는 글자를 넣지 않아야 복사한 글 · 주소가 그대로다
            message.enableRichText = false;
            message.selection.isSelectable = true;
            if (!string.IsNullOrWhiteSpace(n.CaseId)) DsaLine(panel, "dsa-notice-case", "screen.dsa.case", n.CaseId);
            if (!string.IsNullOrWhiteSpace(n.PlayerId)) DsaLine(panel, "dsa-notice-player", "screen.dsa.player", n.PlayerId);
            var row = Put(panel, new VisualElement(), null, "sn-foot-row");
            Put(row, Kit.Button(Stage.T("screen.dsa.ok"), KitButtonKind.Main, () => DismissDsa()), "dsa-notice-ok", null);
            return box;
        }

        // 「사건 번호: …」 한 줄(값은 고를 수 있게 — 문의할 때 복사한다)
        void DsaLine(VisualElement panel, string name, string key, string value)
        {
            var line = Put(panel, Kit.Text(Stage.T(key).Replace("{id}", value), Kit.F2), name, "kit-muted");
            line.AddToClassList("kit-wrap");
            line.enableRichText = false;
            line.selection.isSelectable = true;
        }

        static T Put<T>(VisualElement parent, T child, string name, string cls) where T : VisualElement
        {
            if (name != null) child.name = name;
            if (cls != null) child.AddToClassList(cls);
            parent?.Add(child);
            return child;
        }
    }
}
