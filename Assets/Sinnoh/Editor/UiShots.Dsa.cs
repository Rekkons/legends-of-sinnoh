using System;
using System.Collections.Generic;
using Sinnoh.Client;
using Sinnoh.Data;
using UnityEngine.UIElements;

namespace Sinnoh.Editor
{
    /// <summary>
    /// Unity 계정 알림(DSA — 결정 220, GameFlow.Dsa.cs): 편지함에 가짜 알림을 넣어(서버 없음) 창을 띄운다 — 타이틀 위 · 방 실패 화면 위의 긴 글(굴림) · 판 HUD 위.
    /// 장면마다 창이 뿌리의 맨 끝 · 판이 화면 안 · 글 넘침 없음을 단정한다. 그림은 <c>Logs/Review/dsa/</c>.
    /// </summary>
    public static partial class UiShots
    {
        const string DsaSample = "Unity has taken action on content or an account associated with you under the Digital Services Act. To learn more or to appeal this decision, visit https://unity.com/legal/digital-services-act and include your case ID and player ID.";

        const string DsaLong = DsaSample + " " + DsaSample + " Reference: https://support.unity.com/hc/en-us/requests/new?ticket_form_id=0123456789&subject=dsa-appeal-case-7f3c2a9e-1b4d-4e6f-8a0c-5d9e2b7a1c3f " + DsaSample;

        public static readonly KeyValuePair<string, Action<UiShot>>[] DsaScreens =
        {
            Screen("dsa-notice", s =>                                                         // 타이틀 위: 제목 · 한 줄 · Unity 글 · 사건 번호 · 플레이어 ID · [확인]
            {
                var flow = s.Flow();
                flow.OpenTitle(TitleScreen.Solo);
                DsaShow(s, flow, DsaSample);
            }),
            Screen("dsa-notice-long", s =>                                                    // 방 열기 실패 화면 위 · 긴 글(판 높이를 넘으면 글 칸이 굴린다)
            {
                var flow = s.Flow();
                flow.OpenTitle();
                flow.Room.ShowFail(OnlineFail.RelayAuth, null, true);
                DsaShow(s, flow, DsaLong);
                var scroll = flow.Stage.Root.Q<ScrollView>("dsa-notice-scroll");
                var message = flow.Stage.Root.Q("dsa-notice-message");
                if (message.layout.height <= scroll.layout.height + 1f) throw new InvalidOperationException("긴 글이 글 칸 높이를 넘지 않는다 — 굴림 장면이 아니다");
            }),
            Screen("dsa-notice-board", s =>                                                   // 판 위(보드 HUD 위 맨 끝)
            {
                var flow = ToBoard(s, BoardReadyMs);
                if (flow.Hud == null) throw new InvalidOperationException("보드 HUD가 없다");
                DsaShow(s, flow, DsaSample);
            }),
        };

        static void DsaShow(UiShot s, GameFlow flow, string message)
        {
            flow.Dsa.Offer(new[] { new DsaNotice { Id = "n1", CaseId = "7f3c2a9e-1b4d-4e6f-8a0c-5d9e2b7a1c3f", Message = message, PlayerId = "Zq8vN3kD1xYtR0pLmW5aJc7HbE2s", ProjectId = "proj", CreatedAt = "1794000000000" } });
            flow.Tick(0);
            var root = flow.Stage.Root;
            var box = root.Q("dsa-notice") ?? throw new InvalidOperationException("알림 창이 없다");
            if (root.IndexOf(box) != root.childCount - 1) throw new InvalidOperationException("알림 창이 뿌리의 맨 끝이 아니다");
            s.Panel.Tick(3);
            // 판 · 글 칸(굴림 창)은 화면 안, 글 칸 밖 줄은 넘침 없음. 굴리는 글은 굴림 창 폭 안(세로는 굴린다)
            var panel = root.Q("dsa-notice-panel");
            var scroll = root.Q<ScrollView>("dsa-notice-scroll");
            var text = root.Q("dsa-notice-message");
            var bad = WorkUi.Overflows(panel);
            bad.RemoveAll(line => line.StartsWith("dsa-notice-message", StringComparison.Ordinal) && line.EndsWith("부모 칸 밖으로 나간다", StringComparison.Ordinal));
            if (bad.Count > 0) throw new InvalidOperationException("dsa-notice-panel 글 넘침: " + string.Join(" / ", bad));
            var view = scroll.contentViewport.worldBound;
            UnityEngine.Debug.Log("[UiShots] dsa 글 " + text.worldBound + " · 굴림 창 " + view + " · 판 " + panel.worldBound);
            if (text.worldBound.xMax > view.xMax + 1f || text.worldBound.xMin < view.xMin - 1f) throw new InvalidOperationException("Unity 글이 굴림 창 폭을 넘는다: " + text.worldBound + " / " + view);
            if (view.yMax > panel.worldBound.yMax + 1f) throw new InvalidOperationException("굴림 창이 판 밖으로 나간다");
            var screen = root.worldBound;
            var at = panel.worldBound;
            if (at.xMin < screen.xMin - 1f || at.yMin < screen.yMin - 1f || at.xMax > screen.xMax + 1f || at.yMax > screen.yMax + 1f) throw new InvalidOperationException("알림 판이 화면 밖으로 나간다: " + at + " / " + screen);
        }
    }
}
