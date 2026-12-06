# ADR-0001: Blazor Web App (Static SSR) 단일 프로세스 아키텍처

## Status
Accepted (2026-12-06)

## Context
아웃도어 Go/Caution/No-Go PWA는 카카오톡 단톡방 링크 공유(OG 미리보기), 모바일 음영 지역에서의 빠른 초기 진입, 월 ₩0~₩10,000 수준의 초저비용 운영(256MB~512MB 단일 VM/컨테이너)을 동시에 만족해야 합니다. 백엔드는 `.NET 11` Minimal API + `BackgroundService` + SQLite WAL로 구성되어 있으며, 프론트엔드 기술 선택이 필요했습니다.

## Decision
프론트엔드와 백엔드를 `.NET 11` **Blazor Web App (Static SSR, `--interactivity None`) 단일 프로세스**로 통합합니다.
- 스타일링은 별도 CSS 프레임워크 없이 `:root` CSS 변수 토큰과 `.razor.css` isolation을 사용합니다.
- Service Worker, `PushManager.subscribe`, `navigator.geolocation`, `navigator.share`, iOS 홈 화면 추가 감지만 `wwwroot/js` 소형 스크립트로 분리합니다.
- 배포는 단일 컨테이너(볼륨 마운트 SQLite WAL)로 단순화하며, 기본 대상은 Fly.io(`nrt`)로 하되 국내 공공 API IP 지연·방화벽 차단 회피 및 안정성 확보가 필요한 경우 국내 리전 단일 VPS를 대안으로 채택합니다.

## Deployment Options (월 ₩0~₩10,000 예산)
1. **Fly.io 단일 인스턴스 (`nrt`, 256~512MB + `/data` 볼륨)**: 무료 크레딧 활용 시 월 ₩0~₩5,000. `fly.toml` 배포 자동화가 간편함.
2. **Vultr 서울 512MB ($3.50/월, 약 ₩4,800~₩5,000)**: 국내 서울 IP 제공으로 기상청·에어코리아·해양조사원·산림청 공공 API 호출 지연 최소화 및 해외 IP 간헐적 차단 회피에 유리.
3. **AWS Lightsail 서울 ($5/월, 약 ₩6,800~₩7,000)**: 국내 서울 리전 고정 IP·안정적 네트워크·예측 가능한 월 정액 과금.
   - *배포 전 확인*: `.NET 11` 최소 CPU 기준선인 **`x86-64-v2` (`SSE4.2`, `POPCNT`, `CX16`)** 지원 여부를 인스턴스 생성 직후 `lscpu | grep -E 'sse4_2|popcnt|cx16'`로 검증하고, `DOTNET_GCDynamicAdaptationMode=1` 및 `DOTNET_GCHeapHardLimitPercent=3E`를 유지합니다.

## Alternatives Considered
1. **Blazor WebAssembly Standalone (Cloudflare Pages)**: 정적 호스팅 비용이 ₩0이지만, 초기 런타임 다운로드(2~3MB)로 인앱 브라우저 첫 로드가 느리고 공유 링크용 동적 OG 메타태그 렌더링을 위해 별도 서버 경로가 필요합니다.
2. **Blazor Interactive Server (SignalR)**: C# 이벤트 핸들링이 편리하지만, 동시 접속자마다 서버 메모리를 점유하는 SignalR 회로가 생성되어 소형 VM에 불리하며 산악·해안 모바일 환경에서 연결 끊김이 잦습니다.
3. **Vite + React/Svelte SPA (Cloudflare Pages)**: 클라이언트 생태계가 풍부하지만, 백엔드(.NET 11)와 분리된 빌드·배포 파이프라인이 생기고 동적 OG 카드 서빙을 위해 별도 엣지 함수나 서버 프록시가 필요합니다.

## Consequences
- **장점**: `/v/{spotId}/{activity}/{slot}` 요청 시 첫 HTML 응답에 판정 결과와 OG 메타태그가 즉시 포함되어 첫 화면 표시 속도와 카카오톡 미리보기 품질이 높습니다. 빌드·테스트·배포 단위가 단일 .NET 솔루션으로 통일됩니다.
- **단점**: 활동·시간대 전환은 링크 이동(enhanced navigation)으로 동작하며, 브라우저 전용 API 호출 시 소량의 바닐라 JS를 유지해야 합니다.
