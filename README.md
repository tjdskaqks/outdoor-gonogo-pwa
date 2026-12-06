# 아웃도어 출발판정 PWA (`outdoor-gonogo-pwa`)

낚시·캠핑·등산·러닝 4대 아웃도어 활동의 **출발 가능 여부 (`GO` / `CAUTION` / `NO-GO`)** 를 전국 **200개 실명 아웃도어 포인트(POI)** 기준으로 통합 판정하는 **.NET 11 Blazor Static SSR PWA**입니다.

날씨 앱, 물때 앱, 미세먼지 앱, 산불 지수 사이트를 매번 따로 열어볼 필요 없이 **지금 떠나도 되는지, 언제 출발하는 게 가장 좋은지, 두 곳 중 어디가 더 나은지**를 한 화면에서 바로 결정할 수 있도록 설계했습니다.

---

## 화면 미리보기

### 1. 전국 실시간 지도 스플릿 워크스페이스 (`/`)
활동별(`낚시 · 캠핑 · 등산 · 러닝`) 전국 포인트를 OpenStreetMap 지도와 실시간 피드로 나란히 탐색합니다. 상단 `전체 / GO / 주의 / 불가` 필터와 시도·검색 조건이 지도 마커와 즉시 동기화되며, 지역 선택 시 해당 권역으로 자동 줌인됩니다.

![전국 실시간 지도 스플릿 워크스페이스](docs/images/home-map-workspace.png)

### 2. 상세 출발 판정 · 현장 브리핑 · 48시간 타임라인 (`/v/{id}/{activity}/{slot}`)
스크롤 없이 첫 화면에서 판정 결과와 **현장 KPI 4종(풍속·기온·강수·파고/PM2.5)**, **최적 출발 골든타임**, **활동별 현장 특화 브리핑(낚시 8물 물때 / 등산 일출·일몰 태양 아크 & 하산 마감 / 캠핑 야간 최저기온 & 침낭 스펙 / 러닝 최저 PM2.5 시간대)**을 확인합니다. 아래 48시간 히트스트립을 클릭·호버하면 SVG 기상 추이 차트의 수직 커서가 실시간으로 연동됩니다.

![상세 출발 판정 및 48시간 타임라인](docs/images/verdict-detail-timeline.png)

### 3. 2곳 나란히 헤드투헤드 비교 (`/compare`)
어디로 갈지 고민될 때 두 포인트를 선택해 판정 우세, **48시간 미니 타임라인 흐름**, **항목별 우세 비교표(녹색 하이라이트)**를 한눈에 비교하고 원클릭 `A ↔ B` 스왑 및 단톡방 링크 공유까지 바로 할 수 있습니다.

![2곳 나란히 헤드투헤드 비교](docs/images/compare-head-to-head.png)

---

## 주요 기능

- **전국 200개 아웃도어 포인트 × 4대 활동 통합 판정 (`GO` / `CAUTION` / `NO-GO`)**
  - 방파제·갯바위·캠핑장·명산·러닝코스 등 전국 17개 시도 200개 포인트를 이름·지역·판정 상태별로 즉시 검색·필터링합니다.
  - 즐겨찾기(`내 단골 포인트`)와 `지금 바로 출발 추천` 카드를 제공합니다.
- **48시간 골든타임 자동 추천 & 인터랙티브 기상 추이 차트**
  - 향후 48시간 중 가장 길게 연속되는 `GO` 구간(예: `12/07 20:00 ~ 12/08 22:00 (26시간 연속)`)을 자동 계산합니다.
  - 시간 칸 클릭/호버 시 상세 수치 HUD와 SVG 차트(풍속 영역·실선, 기온 점선·우측 축, 강수 막대) 수직 커서가 함께 움직입니다.
- **추가 외부 API 호출 0건의 활동별 현장 특화 브리핑**
  - **낚시**: 로컬 삭망월 천문 수식(`LunarTide`)으로 8물 체계 물때(조금·무시·사리) 및 조류 세기 계산
  - **등산**: NOAA 천문 수식(`SunCalc`)으로 포인트 위경도별 일출·일몰 태양 아크 SVG 게이지 및 일몰 90분 전 하산 마감 시각 안내
  - **캠핑**: 향후 24시간 야간 최저기온 분석 및 계절별 침낭 스펙 가이드
  - **러닝**: 24시간 중 초미세먼지(PM2.5) 최저 최적 러닝 시간대 추천
- **장비·민감도 프리셋 & 커스텀 한계값 오버라이드**
  - 기본 임계치 외에도 `루프탑 텐트 차박(풍속 7 m/s No-Go)`, `멀미 민감 선상낚시(파고 1.2 m No-Go)`, `등산 초보`, `호흡기 민감 러닝` 프리셋과 사용자 직접 숫자 오버라이드를 지원합니다.
- **단톡방 공유용 PNG 리포트 카드(1080×1350) & PWA**
  - 상세 화면에서 `리포트 카드 저장·공유`를 누르면 HTML5 Canvas로 1080×1350 모바일 카드를 즉시 생성해 모바일 Web Share API 공유 또는 PNG 다운로드를 제공합니다.
  - **RFC 8291 (`AES128GCM`) Web Push** 전환 알림(`GO ↔ NO-GO`), 필드 다크/라이트 모드(Leaflet 다크 타일 필터 연동), 카카오톡 인앱 브라우저(`KAKAOTALK` UA) 감지 시 외부 브라우저 열기 → 홈 화면 추가 2단계 안내 모달을 내장했습니다.

---

## 아키텍처 & 초저비용 설계 (월 ₩0 ~ ₩10,000)

| 항목 | 선택 기술 및 설계 |
|---|---|
| **런타임 & 웹 UI** | `.NET 11` (C# 14/15), Blazor Web App Static SSR (`--interactivity None`), Minimal API |
| **저장소** | 단일 SQLite WAL (`outdoor.db`) — 별도 DB 서버 비용 ₩0 |
| **쿼터 보호 (2계층 매핑)** | 백엔드는 전국 **60개 수집 격자**만 50분 캐시로 수집하고, 프론트의 **200개 포인트**가 최근접 격자를 공유 (일출·일몰/물때는 로컬 수식 계산으로 외부 호출 0건) |
| **장애 격리** | 기상청·에어코리아·국립해양조사원·산림청 4개 페처를 독립 격리 — 일부 기관 장애 시에도 나머지 정상 적재 + 직전 스냅샷 유지 + UI `추정` 배지 표시 |
| **Web Push 키 관리** | 첫 기동 시 ECDSA P-256 VAPID 키 쌍을 자동 생성해 SQLite `app_secrets` 테이블에 영구 저장(수동 키 발급 불필요) |
| **저메모리 가드레일** | Source-Generated `System.Text.Json`(`AppJsonContext`), `FrozenDictionary`, Bounded `Channel<T>`, `DATAS` + `DOTNET_GCHeapHardLimitPercent=3E` |

---

## 빠른 시작 (로컬 실행 — API 키 없이 바로 체험 가능)

사전 준비: [.NET 11 SDK](https://dotnet.microsoft.com/) (`global.json` 기준 `11.0.100`)

```powershell
git clone https://github.com/tjdskaqks/outdoor-gonogo-pwa.git
cd outdoor-gonogo-pwa

dotnet build
dotnet test
dotnet run --project src/OutdoorGoNoGo.App --urls http://localhost:5120
```

> **API 키를 넣지 않아도 바로 동작합니다.**
> `PublicApi:ServiceKey`가 비어 있으면 결정론적 시뮬레이션 소스(`SimulatedConditionSource`)가 전국 60개 격자(200개 포인트 연동)의 48시간 데이터를 즉시 생성해 모든 화면과 테스트를 체험할 수 있습니다.

---

## 공공데이터포털(`data.go.kr`) 무료 API 신청 및 실데이터 연동 방법

실제 실시간 기상·파고·미세먼지·산불 데이터를 연동하려면 **공공데이터포털 인증키 단 1개(`PublicApi:ServiceKey`)**만 발급받아 설정하면 됩니다.

### 1단계: 공공데이터포털 로그인 및 3개 Open API 활용신청

[공공데이터포털 (https://www.data.go.kr)](https://www.data.go.kr)에 회원가입/로그인한 뒤 아래 **3개 데이터셋**을 검색해 각각 **[활용신청]**을 눌러주세요. (3건 모두 무료·자동승인)

| # | 제공 기관 | 공공데이터포털 검색어 (정확한 데이터셋명) | 호출 엔드포인트 & 비고 |
|---|---|---|---|
| **1** | **기상청** | `기상청_단기예보 ((구)_동네예보) 조회서비스` | `VilageFcstInfoService_2.0/getVilageFcst`<br>풍속·기온·강수량·해안 파고(`WAV`)를 1회 호출로 48시간 일괄 파싱 |
| **2** | **한국환경공단** | `한국환경공단_에어코리아_대기오염정보` | `ArpltnInforInqireSvc/getCtprvnRltmMesureDnsty`<br>일 500건 개발 한도를 지키기 위해 **17개 시도 일괄 조회(408건/일)** 방식 적용 |
| **3** | **산림청 국립산림과학원** | `산림청 국립산림과학원_산불위험예보정보` (`15084817`) | `forestPointV2/forestPointListSidoSearchV2`<br>시도별 산불위험지수 조회 (`ServiceKey` 대문자 파라미터 자동 처리) |

> **참고 (추가 키가 필요 없는 이유)**
> - **일출·일몰 / 낚시 물때**: 앱 내부 천문 수식(`SunCalc`, `LunarTide`)으로 계산하므로 천문연 API 신청이 필요 없습니다.
> - **해상 파고**: 국립해양조사원 바다누리 키(`PublicApi:KhoaServiceKey`)는 선택 사항입니다. 미설정 시 기상청 해안 격자의 파고(`WAV`) 데이터를 자동으로 사용합니다.
> - **Web Push VAPID 키**: 첫 실행 시 자동 생성·저장되므로 수동으로 만들지 않아도 됩니다.

### 2단계: 통합 인증키 복사

1. 공공데이터포털 우측 상단 **[마이페이지] → [데이터 활용] → [Open API] → [활용신청 현황]**으로 이동합니다.
2. 위 3개 API 중 아무 항목이나 클릭해 **일반 인증키 (Decoding)** 값을 복사합니다.
   - 3개 API 모두 같은 계정의 **동일한 통합 인증키 1개**를 공유합니다.
   - *(만약 Encoding 키를 넣더라도 내부 `PublicApiKeyNormalizer`가 이중 인코딩을 자동 방지합니다.)*
   - *활용신청 직후 키가 게이트웨이에 동기화되기까지 **최대 10분~1시간** 정도 걸릴 수 있습니다.*

### 3단계: 로컬 시크릿 등록 및 실데이터 실행

비밀키가 Git에 커밋되지 않도록 반드시 `dotnet user-secrets`에 저장하세요.

```powershell
cd src/OutdoorGoNoGo.App
dotnet user-secrets init
dotnet user-secrets set "PublicApi:ServiceKey" "<복사한_일반인증키_Decoding>"
```

등록 후 `Development` 환경으로 실행하면 `user-secrets`가 자동 로드되어 실시간 공공데이터 수집이 시작됩니다:

```powershell
# Windows PowerShell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/OutdoorGoNoGo.App --urls http://localhost:5120
```

> *(선택 사항) 국립해양조사원 바다누리 정밀 부이/조석 데이터를 추가 연동하고 싶다면 `dotnet user-secrets set "PublicApi:KhoaServiceKey" "<바다누리_키>"`만 더 설정하면 됩니다.*

---

## SQLite 운영 보안 체크리스트

- 모든 SQLite 쿼리는 파라미터 바인딩(`$param`)만 사용해 SQL Injection을 원천 차단합니다.
- DB 파일(`/data/outdoor.db`)은 정적 웹 루트(`wwwroot`) 외부에 저장되며 `MapStaticAssets()`로 절대 노출되지 않습니다.
- 컨테이너는 비루트 계정(`USER $APP_UID`)으로 실행되며, 앞단에 HTTPS 리버스 프록시(Fly.io / Caddy / Nginx)를 두고 `/data` 볼륨 파일 권한을 `600`으로 유지하세요.

---

## 배포 가이드 (Fly.io / Vultr 서울 / AWS Lightsail 서울)

배포 전 리눅스 VM/컨테이너 CPU가 `.NET 11` 최소 기준선 **`x86-64-v2` (`sse4_2`, `popcnt`, `cx16`)** 를 지원하는지 확인하세요:

```bash
lscpu | grep -E 'sse4_2|popcnt|cx16'
```

컨테이너(`Dockerfile`)에는 256MB~512MB 저사양 환경의 OOM 방지를 위해 `DOTNET_GCDynamicAdaptationMode=1` (`DATAS`)과 `DOTNET_GCHeapHardLimitPercent=3E` (~62% GC 힙 상한)가 기본 설정되어 있습니다.

### 1. Fly.io (`fly.toml` 포함)
```bash
fly volumes create outdoor_data --region nrt --size 1
fly secrets set PublicApi__ServiceKey="<공공데이터포털_인증키>"
fly deploy
```

### 2. Vultr 서울 512MB (\$3.50/월) / AWS Lightsail 서울 (\$5/월)
국내 서울 IP를 사용하면 국내 공공 API 지연과 방화벽 이슈를 최소화할 수 있습니다.

```bash
docker build -t outdoor-gonogo-pwa .
docker run -d --name outdoor --restart unless-stopped \
  -p 8080:8080 \
  -v /var/lib/outdoor-data:/data \
  -e PublicApi__ServiceKey="<공공데이터포털_인증키>" \
  outdoor-gonogo-pwa
```
앞단에 Caddy 또는 Nginx로 HTTPS 리버스 프록시를 연결하면 PWA 설치 및 Web Push 동작 조건(HTTPS)이 충족됩니다.

---

## AI 에이전트 개발 워크플로우 (사용한 스킬 & MCP 가이드)

이 프로젝트는 AI 코딩 에이전트(Antigravity)와 함께 **TDD → IDE 정적 검증 → 디자인 시스템 리디자인 → 브라우저 시각 QA** 루프로 구축했습니다. 동일한 개발 환경을 재현하려면 아래 스킬과 MCP 서버를 연결하세요.

### 1. 사용한 스킬 (Skills)

| 구분 | 스킬 | 역할 |
|---|---|---|
| **백엔드·테스트** | `tdd` | 도메인 판정 엔진(`VerdictEngine`, `SunCalc`, `LunarTide`, `TimelineAnalyzer`), SQLite WAL, 공공 API 4개 페처, Web Push를 테스트 우선(Red-Green-Refactor)으로 구현 (173개 테스트 통과) |
| **도메인·ADR** | `domain-modeling` | [GLOSSARY.md](GLOSSARY.md) 용어 사전 및 [docs/adr/0001-blazor-static-ssr-single-process.md](docs/adr/0001-blazor-static-ssr-single-process.md) 아키텍처 결정 기록 작성 |
| **디자인 시스템** | [`ui-ux-pro-max-skill`](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill) | 아웃도어 텔레메트리 팔레트(Deep Marine `#0B253A` · Sky Blue `#0284C7` · Sun Amber `#F59E0B` · Field Dark `#07131E`), 타이포그래피, 48시간 차트 가이드 도출 |
| **UI 구조·폴리싱** | [`impeccable`](https://github.com/pbakaus/impeccable) | 홈 스플릿 지도 워크스페이스, 상세 KPI 히어로·48h 커서 차트, 2곳 헤드투헤드 비교 레이아웃 개편 및 WCAG AA·모바일(390px) 가로 넘침 0px 폴리싱 |

### 2. 사용한 MCP 서버 (MCP Servers)

#### ① 개인 지식베이스 MCP — [`tjdskaqks/knowledge-mcp`](https://github.com/tjdskaqks/knowledge-mcp)
- **역할**: 별도 API 비용 없는 로컬 `.NET 11 + SQLite FTS5(trigram) + sqlite-vec + ONNX` 하이브리드 검색 MCP 서버입니다. 이번 프로젝트에서 `.NET 11` 저메모리·직렬화 가드레일(`ADR-002`, `ADR-004`)을 조회하고, 신규 아키텍처 결정(`ADR-005`, `ADR-006`)을 `add_note`로 영구 축적하는 데 사용했습니다.
- **사용 도구**: `search_tech_radar`, `get_architecture_note`, `get_item`, `add_note`
- **설치 및 연결 방법**:
  1. [tjdskaqks/knowledge-mcp Releases](https://github.com/tjdskaqks/knowledge-mcp/releases)에서 OS별 바이너리(`win-x64.zip` / `osx-arm64.tar.gz` / `linux-x64.tar.gz`)를 받아 `~/.knowledge-mcp`에 압축 해제합니다.
  2. 초기 지식 DB를 생성합니다:
     ```powershell
     & "$env:USERPROFILE\.knowledge-mcp\KnowledgeMcp.exe" collect --db "$env:USERPROFILE\.knowledge-mcp\knowledge.sqlite"
     ```
  3. 사용 중인 AI 클라이언트(Antigravity / Gemini CLI / Claude Desktop 등)의 MCP 설정에 STDIO 서버로 등록합니다:
     ```json
     {
       "mcpServers": {
         "knowledge": {
           "command": "C:/Users/<사용자명>/.knowledge-mcp/KnowledgeMcp.exe",
           "args": ["serve", "--db", "C:/Users/<사용자명>/.knowledge-mcp/knowledge.sqlite"]
         }
       }
     }
     ```
  *(자세한 ONNX 임베딩 모델 다운로드 및 macOS/Linux 설정은 [`tjdskaqks/knowledge-mcp`](https://github.com/tjdskaqks/knowledge-mcp) README를 참고하세요.)*

#### ② IDE 정적 분석·빌드 검증 — `jetbrains-rider` MCP
- **역할**: JetBrains Rider에서 `OutdoorGoNoGo.slnx`를 연 상태에서 코드 수정 직후마다 IDE 컴파일러 진단과 빌드를 즉시 검증합니다.
- **사용 도구**: `get_file_problems`, `build_solution_start`, `build_solution_state`
- **검증 루프**: Rider MCP(경고 0 · 오류 0 확인) → 로컬 CLI `dotnet build` & `dotnet test` → 내장 `browser` 에이전트 데스크톱(`1440×900`)·모바일(`390×844`) 시각 QA 순으로 매 단계를 마감했습니다.

---

## 프로젝트 구조 및 설계 문서

```text
outdoor-gonogo-pwa/
├── docs/
│   ├── adr/0001-blazor-static-ssr-single-process.md   # 단일 프로세스·저비용 아키텍처 결정 기록
│   └── images/                                        # README 스크린샷
├── src/OutdoorGoNoGo.App/
│   ├── Components/                                    # Blazor Static SSR 페이지 (Home, Verdict, Compare)
│   ├── Domain/                                        # VerdictEngine, TimelineAnalyzer, SunCalc, LunarTide, PoiCatalog(200)
│   ├── Data/                                          # SqliteSnapshotStore, PublicApi(4개 격리 페처), AppJsonContext
│   ├── Push/                                          # RFC 8291 Web Push, SqliteVapidKeyStore, Bounded Channel Worker
│   └── wwwroot/                                       # app.css, js/app.js(Leaflet·Canvas PNG), sw.js(v3), OG 이미지 12종
├── tests/OutdoorGoNoGo.Tests/                         # xUnit 단위·통합 테스트 (173개 통과)
├── GLOSSARY.md                                        # 도메인 용어 사전
├── Dockerfile
└── fly.toml
```
