# 아웃도어 출발판정 PWA (`outdoor-gonogo-pwa`)

낚시·캠핑·등산·러닝 4대 아웃도어 활동의 **출발 가능 여부 (`GO` / `CAUTION` / `NO-GO`)** 를 전국 **200개 아웃도어 포인트(POI)** 기준으로 통합 판정하는 `.NET 11` Blazor Static SSR PWA입니다.

## 주요 특징
- **단일 `.NET 11` 프로세스**: Blazor Web App Static SSR(`--interactivity None`) + Minimal API + `BackgroundService` 배치 수집기 + SQLite WAL + `Lib.Net.Http.WebPush` (RFC 8291 `AES128GCM`).
- **2계층 포인트/수집 구조 (추가 API 비용 0건)**:
  - 백엔드 수집은 **전국 60개 기상·해양·대기 수집 격자** + 50분 배치 캐시로 쿼터 보호(기상청 1회 호출로 48시간 일괄 파싱, 에어코리아 17개 시도 일괄 408건/일).
  - 사용자 화면은 **전국 200개 포인트(방파제·갯바위·캠핑장·명산·러닝코스)** 검색·탐색을 지원하며, 각 포인트가 최근접 수집 격자 스냅샷을 공유하되 일출·일몰(`SunCalc`)은 자체 위경도로 정확히 계산.
- **설정 키 최소화 (필수 키 단 1개)**:
  - **`PublicApi:ServiceKey` (공공데이터포털 통합 인증키 1개)** 로 기상청·에어코리아·산림청 3개 기관을 모두 연동.
  - **VAPID Web Push 키는 수동 입력 불필요**: 앱 첫 기동 시 ECDSA P-256 키 쌍을 자동 생성해 SQLite `app_secrets`에 영구 저장.
  - **바다누리 키(`PublicApi:KhoaServiceKey`)는 선택 사항**: 미설정 시 기상청 해안 격자 `WAV`(파고) 데이터를 자동 사용.
- **4대 활동 임계치 & 프리셋/커스텀 오버라이드**: `rooftop-tent`(루프탑 텐트 풍속 7 m/s No-Go), `seasick-boat`(선상낚시 파고 1.2 m No-Go), `beginner-hiking`, `sensitive-running` 및 URL 쿼리 커스텀 한계값 지원.
- **PWA & 공유**: `/v/{pointId}/{activity}/{slot}` 서버 렌더링 OG 메타태그 + 12종 OG 카드 이미지, iOS Safari 홈 화면 추가 안내, 카카오톡 인앱 브라우저(`KAKAOTALK` UA) 감지 시 외부 브라우저 열기 → 홈 화면 추가 2단계 모달.

## 로컬 실행
```powershell
dotnet build
dotnet test
dotnet run --project src/OutdoorGoNoGo.App --urls http://localhost:5120
```
API 키를 설정하지 않아도 결정론적 `SimulatedConditionSource`가 전국 60개 수집 격자(200개 POI 연동)의 48시간 스냅샷을 자동 생성해 즉시 실행됩니다.

## 실 공공 API 연동 (키 1개만 설정)
```powershell
cd src/OutdoorGoNoGo.App
dotnet user-secrets init
dotnet user-secrets set "PublicApi:ServiceKey" "<공공데이터포털-일반인증키-Decoding>"
```
*(선택 사항: 조석·해양 부이 정밀 데이터가 필요할 때만 `PublicApi:KhoaServiceKey`를 추가하면 됩니다. VAPID 키는 자동 생성됩니다.)*

## SQLite 운영 보안 체크리스트
- 모든 SQLite 쿼리는 파라미터 바인딩(`$param`)만 사용해 SQL Injection을 원천 차단합니다.
- DB 파일(`/data/outdoor.db`)은 정적 웹 루트(`wwwroot`) 밖에 위치하며 `MapStaticAssets()`로 절대 노출되지 않습니다.
- 컨테이너는 비루트 계정(`USER $APP_UID`)으로 실행되며, 앞단에 HTTPS 리버스 프록시(Fly.io / Caddy / Nginx)를 두고 `/data` 볼륨 파일 권한을 `600`으로 유지하세요.

## 배포 가이드 (월 ₩0~₩10,000)
배포 전 리눅스 VM/컨테이너 CPU가 `.NET 11` 최소 기준선 **`x86-64-v2` (`sse4_2`, `popcnt`, `cx16`)** 를 지원하는지 확인하세요:
```bash
lscpu | grep -E 'sse4_2|popcnt|cx16'
```
모든 배포 환경에서 `DOTNET_GCDynamicAdaptationMode=1` (`DATAS`)과 `DOTNET_GCHeapHardLimitPercent=3E` (~62% GC 힙 상한)를 적용해 256MB~512MB 환경의 `OOMKilled (Exit 137)`를 방지합니다.

1. **Fly.io (기본, `fly.toml` 포함)**:
   ```bash
   fly volumes create outdoor_data --region nrt --size 1
   fly secrets set PublicApi__ServiceKey="..."
   fly deploy
   ```
2. **Vultr 서울 512MB ($3.50/월) / AWS Lightsail 서울 ($5/월)**:
   - 국내 서울 IP로 공공 API 저지연·안정성 확보에 유리합니다.
   - Docker 설치 후:
   ```bash
   docker build -t outdoor-gonogo-pwa .
   docker run -d --name outdoor --restart unless-stopped \
     -p 8080:8080 -v /var/lib/outdoor-data:/data \
     -e PublicApi__ServiceKey="..." \
     outdoor-gonogo-pwa
   ```
   - 앞단에 Caddy/Nginx로 HTTPS 리버스 프록시를 연결하면 Web Push와 PWA 설치 조건(HTTPS)이 충족됩니다.
