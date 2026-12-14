# com.unity.transport 6.6.0 — sinnoh 패치 사본

이 폴더는 Unity 6000.6.3f1에 들어 있는 `com.unity.transport` 6.6.0(builtin, `Editor/Data/Resources/PackageManager/BuiltInPackages/com.unity.transport`)의 사본이다(embedded package). 결정 219. 같은 결함을 isekai가 먼저 찾아 고쳤다(isekai `Packages/com.unity.transport/ISEKAI-PATCH.md`) — 바꾼 줄은 그것과 같다.

## 왜

Unity Relay를 보안 WebSocket(`wss`)으로 쓰면(`RelayLink.ConnectionType = "wss"`, `NetBootstrap.AddTransport`의 `UseWebSockets = true`), 큰 데이터를 받는 쪽(손님)이 게임 갱신을 한꺼번에 받을 때 연결이 조용히 멈추고 30초 뒤(`DisconnectTimeoutMS`) 양쪽이 `ProtocolTimeout`으로 끊는다. 직접 연결(ws, 암호화 없음)에서는 생기지 않는다.

원인은 `Runtime/Layers/TLSLayer.cs`의 `ReceiveJob.ProcessDataMessage`다.

- 해독 버퍼(`k_DecryptBufferSize`)가 2944바이트(`AbsoluteMaxMessageSize * 2`)뿐이다.
- TCP 조각 하나가 TLS 레코드(평문 최대 16KB)를 끝내면 평문이 한꺼번에 풀려 버퍼가 찬다.
- 버퍼가 차면 루프가 멈추고, 그 TCP 조각에 남은 암호문을 읽지 않은 채 패킷을 비운다(`SetUnsafeMetadata(0, …)`). 암호문 일부가 사라져 TLS 흐름이 깨진다.
- 그 뒤 `unitytls_client_read_data`가 모두 오류를 내지만 `CheckForFailedClient`가 잡지 않아 연결은 열린 채 아무것도 받지 못한다.

6000.6.3f1과 6000.6.11f1의 builtin `TLSLayer.cs`는 바이트까지 같다(2026-12-14 확인). 다른 파일 몇 개(`DTLSLayer` · `WebSocketLayer` · `SimpleConnectionLayer` · `UDPNetworkInterface` · `NetworkTransportInterface`)는 두 판이 다르므로, 이 사본은 isekai 사본이 아니라 6000.6.3f1 builtin에서 떴다.

## 바꾼 것 (`Runtime/Layers/TLSLayer.cs`만, 줄마다 `SINNOH-PATCH` 주석)

1. `k_DecryptBufferSize`를 `16384 * 2 + AbsoluteMaxMessageSize * 2`(약 35KB)로 키웠다. TLS 레코드 하나가 한꺼번에 풀려도 담긴다. 버퍼는 `TLSConnectionData` 안의 `fixed` 배열에서 따로 잡은 포인터(`UnsafeUtility.Malloc`, `Disconnect` · `Dispose`에서 `Free`)로 바꿨다 — 구조체 안에서 키우면 값으로 넘기는 곳에서 `InvalidProgramException: Passing an argument of size`가 난다.
2. 그래도 버퍼가 차서 암호문이 남으면 버리지 않고 오류 로그(`[Transport] TLS decrypt buffer overflow; …`)를 남긴 뒤 연결을 끊는다(조용히 멈추는 대신 바로 재접속하게).
3. `HandleConnectedState`가 남은 평문을 한 차례에 패킷 하나가 아니라 받기 큐가 받는 만큼 다 넘긴다(`if` → `while`). 순서는 그대로다(버퍼 앞에서부터 꺼내고 큐 뒤에 붙임).

그 밖의 파일은 builtin 원본 그대로다(`.meta` 포함). 라이선스는 원본의 `LICENSE.md`(Unity Companion License) 그대로 — Unity로 만든 이 프로젝트와 함께 고친 사본을 배포하는 것은 그 허락 범위다.

## 확인 (2026-12-14)

PlayMode `NetLoopTests.M7_Online_RelaySoak_…`(Explicit · Online — 실제 UGS 익명 로그인 · Relay wss, 방장 + 손님 셋의 4인 판, 봇이 0.5–8초 몰아 두고 0.3–35초 쉬기를 번갈아 함). 길이는 환경 변수 `SINNOH_SOAK_MIN`(분, 기본 3).

| 판 | 길이 | 손님 끊김 | 버림 · 넘침 로그 | 명령 | 손님 1에게 |
|---|---|---|---|---|---|
| builtin + 진단 로그 한 줄(고치기 전) | 4.0분 | 9 | 버림 11 | 863 | — |
| builtin + 진단 로그 한 줄(고치기 전, 다시) | 4.0분 | 7 | 버림 7 | 532 | 923 KiB |
| 이 사본(고친 뒤) | 12.0분 | 0 | 넘침 0 | 7902 | 17,492 KiB |

- 고치기 전: 손님 셋이 18–30초 만에 멈춰 30초 뒤 `Reconnecting`으로 떨어지고, 다시 붙은 뒤에도 몇십 초마다 되풀이했다(지역 asia-northeast1). 진단 로그는 버리는 자리에 잠시 넣은 `LogWarning` 한 줄(커밋하지 않음)이다.
- 고친 뒤: 같은 시험 12분 끊김 0, 넘침 오류 로그 0, 큐 넘침 로그 0(시험 통과). 몰아 두기 동안 명령이 막히지 않아 고치기 전보다 명령이 열 배 넘게 나아갔다.
- 가장 큰 델타 10,381바이트 · 가장 큰 스냅샷 8,248바이트(4인 판).

## Unity를 올릴 때

1. 새 에디터의 `Editor/Data/Resources/PackageManager/BuiltInPackages/com.unity.transport`와 이 폴더를 비교한다.
2. 새 판에서 위 결함이 고쳐졌으면(`TLSLayer.ProcessDataMessage`가 남은 암호문을 버리지 않으면) 이 폴더를 지우고 builtin으로 돌아간다(`Packages/packages-lock.json`의 `com.unity.transport`가 다시 `builtin`으로 바뀐다). 공개 사본 규칙(`Tools/release/public-rules.json`의 `secret` · `rom-wording` 규칙 `allow`)의 이 폴더 줄도 함께 지운다.
3. 아니면 새 판을 복사해 위 세 곳만 다시 고친다.
4. 확인: 배치 PlayMode `-testFilter "NetLoopTests\.M7_Online_RelaySoak"`을 `SINNOH_SOAK_MIN=10` 이상으로 돌려 손님 끊김 0 · TLS 로그 0.
