# 아웃도어 출발판정 PWA (`outdoor-gonogo-pwa`)

낚시·캠핑·등산·러닝 4대 아웃도어 활동의 **출발 가능 여부 (`GO` / `CAUTION` / `NO-GO`)** 를 전국 60개 대표 거점 기준으로 통합 판정하는 `.NET 11` Blazor Static SSR PWA입니다.

## 주요 특징
- **단일 `.NET 11` 프로세스**: Blazor Web App Static SSR(`--interactivity None`) + Minimal API + `BackgroundService` 배치 수집기 + SQLite WAL + `Lib.Net.Http.WebPush` (RFC 8291 `AES128GCM`).
- **4대 활동 임계치 & 프리셋/커스텀 오버라이드**: `VerdictEngine` 순수 함수 + `FrozenDictionary` 임계치/프리셋(`rooftop-tent`, `seasick-boat`, `beginner-hiking`, `sensitive-running`) + URL 쿼리 커스텀 한계값 지원.
- **공공 API 쿼터 보호 및 기관별 장애 격리**:
  - 일출·일몰은 서버 내 로컬 `SunCalc` 천문 수식으로 계산(외부 호출 0건).
  - 기상청(`-999`/`999` 결측 vs 영하 기온 구분, 육상 격자 파고 0 오진 차단, EUC-KR 폴백), 에어코리아(17개 시도 일괄 조회 = 408건/일), 국립해양조사원(해안 거점 전용), 산림청(3시간 캐시)을 독립 페처로 격리.
  - 일부 기관 장애 시 나머지 기관 데이터는 정상 적재하고 실패 항목만 직전 SQLite 스냅샷으로 폴백하며 UI에 `추정` 배지 표시.
- **PWA & 공유**: `/v/{spotId}/{activity}/{slot}` 서버 렌더링 OG 메타태그 + 12종 OG 카드 이미지, iOS Safari 홈 화면 추가 안내, 카카오톡 인앱 브라우저(`KAKAOTALK` UA) 감지 시 외부 Safari/Chrome 열기 → 홈 화면 추가 2단계 모달.

## 로컬 실행
```powershell
dotnet build
dotnet test
dotnet run --project src/OutdoorGoNoGo.App --urls http://localhost:5120
```
공공 API 키를 설정하지 않으면 결정론적 `SimulatedConditionSource`가 전국 60개 거점의 48시간 스냅샷을 자동 생성해 즉시 실행됩니다.

## 시크릿 설정 (`dotnet user-secrets`)
```powershell
cd src/OutdoorGoNoGo.App
dotnet user-secrets init
dotnet user-secrets set "PublicApi:ServiceKey" "<공공데이터포털-일반인증키>"
dotnet user-secrets set "PublicApi:KhoaServiceKey" "<바다누리-인증키>"
dotnet user-secrets set "Vapid:PublicKey" "<VAPID-PUBLIC-KEY>"
dotnet user-secrets set "Vapid:PrivateKey" "<VAPID-PRIVATE-KEY>"
dotnet user-secrets set "Vapid:Subject" "mailto:you@example.com"
```

## 배포 가이드 (월 ₩0~₩10,000)
배포 전 리눅스 VM/컨테이너 CPU가 `.NET 11` 최소 기준선 **`x86-64-v2` (`sse4_2`, `popcnt`, `cx16`)** 를 지원하는지 확인하세요:
```bash
lscpu | grep -E 'sse4_2|popcnt|cx16'
```
모든 배포 환경에서 `DOTNET_GCDynamicAdaptationMode=1` (`DATAS`)과 `DOTNET_GCHeapHardLimitPercent=3E` (~62% GC 힙 상한)를 적용해 256MB~512MB 환경의 `OOMKilled (Exit 137)`를 방지합니다.

1. **Fly.io (기본, `fly.toml` 포함)**:
   ```bash
   fly volumes create outdoor_data --region nrt --size 1
   fly secrets set PublicApi__ServiceKey=... Vapid__PublicKey=... Vapid__PrivateKey=...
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
     -e Vapid__PublicKey="..." -e Vapid__PrivateKey="..." \
     outdoor-gonogo-pwa
   ```
   - 앞단에 Caddy/Nginx로 HTTPS 리버스 프록시를 연결하면 Web Push와 PWA 설치 조건(HTTPS)이 충족됩니다.
