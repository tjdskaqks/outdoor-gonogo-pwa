# Outdoor Go/No-Go

아웃도어 활동(낚시, 캠핑, 등산, 러닝)을 위해 전국 주요 거점의 기상·대기·해양·산불 조건을 종합하고 출발 가능 여부를 판정하는 도메인입니다.

## Language

**Spot**:
기상청 예보 격자, 최근접 대기측정소, 산불 권역, 그리고 해안 지점의 경우 해양 관측소가 매핑된 백엔드 수집 기준 거점.
_Avoid_: Location, Area, Place

**PointOfInterest**:
사용자가 검색하고 선택하는 실제 낚시 포인트(방파제·갯바위·저수지), 캠핑장, 산, 러닝코스. 가장 가까운 **Spot**의 **ConditionSnapshot**을 공유하되 일출·일몰은 자체 위경도로 계산합니다.
_Avoid_: Marker, Pin, Venue

**Terrain**:
**Spot**의 지형 분류(`Coastal`, `Inland`, `Mountain`, `Urban`). 어떤 지표가 **Verdict**에 적용되는지를 결정합니다.
_Avoid_: RegionType, Category

**Activity**:
사용자가 출발 가능 여부를 판단하려는 아웃도어 활동 유형(`Fishing`, `Camping`, `Hiking`, `Running`).
_Avoid_: Sport, Hobby, Mode

**ConditionSnapshot**:
특정 **Spot**과 목표 시각에 대해 수집된 풍속, 파고, 강수, 초미세먼지, 산불위험지수, 기온, 기상특보, 일몰 시각을 정규화한 불변 환경 묶음.
_Avoid_: WeatherData, ForecastRecord

**Freshness**:
**ConditionSnapshot**의 최신성 상태(`Fresh`, `Estimated`, `Stale`, `Missing`). 일부 기관 장애로 직전 값 폴백·추정이 섞인 경우 `Estimated`, 기준 시각 대비 3시간을 초과해 지연된 스냅샷은 `Stale`로 분류합니다.
_Avoid_: CacheState, Staleness

**Verdict**:
특정 **Activity**, **Spot**, **DepartureSlot**에 대해 산출되는 최종 출발 판정 등급(`Go`, `Caution`, `NoGo`).
_Avoid_: Status, Score, Grade

**LimitingFactor**:
**Verdict**가 `Caution` 또는 `NoGo`로 결정된 구체적 지표와 한국어 사유.
_Avoid_: WarningReason, AlertDetail

**DepartureSlot**:
사용자가 출발을 계획하는 기준 시간대 프리셋(`now`, `today15`, `tomorrow06`, `tomorrow09`, `tomorrow14`).
_Avoid_: TimeWindow, ScheduleTab
