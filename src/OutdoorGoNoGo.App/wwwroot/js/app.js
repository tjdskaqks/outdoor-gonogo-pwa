(() => {
  const A2HS_KEY = 'outdoor_ios_a2hs_dismissed';
  const KAKAO_KEY = 'outdoor_kakao_modal_dismissed';
  const THEME_KEY = 'outdoor_theme';
  const FAV_KEY = 'outdoor_favorites_v1';

  let leafletMap = null;
  let leafletTileLayer = null;

  if ('serviceWorker' in navigator) {
    window.addEventListener('load', () => {
      navigator.serviceWorker.register('/sw.js').catch(() => {});
    });
  }

  function isDarkMode() {
    return document.documentElement.getAttribute('data-theme') === 'dark';
  }

  function applyTheme(mode) {
    if (mode === 'dark') {
      document.documentElement.setAttribute('data-theme', 'dark');
    } else {
      document.documentElement.removeAttribute('data-theme');
    }
    window.localStorage.setItem(THEME_KEY, mode);
  }

  function updateMapTiles() {
    if (!leafletMap || !window.L || leafletTileLayer) return;
    leafletTileLayer = window.L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      attribution: '&copy; OpenStreetMap contributors',
      maxZoom: 18
    }).addTo(leafletMap);
  }

  async function initMapIfPresent() {
    const mapEl = document.querySelector('[data-outdoor-map]');
    if (!mapEl) return;
    if (!window.L) {
      window.setTimeout(initMapIfPresent, 200);
      return;
    }

    const activity = mapEl.getAttribute('data-activity') || 'hiking';
    const sido = mapEl.getAttribute('data-sido') || '';
    const q = mapEl.getAttribute('data-q') || '';
    const verdict = mapEl.getAttribute('data-verdict') || '';
    const mapKey = `${activity}|${sido}|${q}|${verdict}`;

    if (mapEl.dataset.initialized === mapKey && leafletMap) {
      return;
    }

    if (leafletMap) {
      leafletMap.remove();
      leafletMap = null;
      leafletTileLayer = null;
    }

    mapEl.innerHTML = '';
    mapEl.dataset.initialized = mapKey;

    leafletMap = window.L.map(mapEl, { zoomControl: true, scrollWheelZoom: false }).setView([36.35, 127.85], 7);
    updateMapTiles();

    try {
      const qs = new URLSearchParams({ activity });
      if (sido) qs.set('sido', sido);
      if (q) qs.set('q', q);
      if (verdict) qs.set('verdict', verdict);

      const resp = await fetch(`/api/map/points?${qs.toString()}`);
      if (!resp.ok) return;
      const points = await resp.json();

      const colorByVerdict = {
        go: '#059669',
        caution: '#D97706',
        nogo: '#DC2626',
        missing: '#64748B'
      };
      const labelByVerdict = {
        go: 'GO',
        caution: 'CAUTION',
        nogo: 'NO-GO',
        missing: '대기'
      };

      const latLngs = [];
      for (const pt of points) {
        latLngs.push([pt.lat, pt.lon]);
        const fill = colorByVerdict[pt.verdict] || '#64748B';
        const marker = window.L.circleMarker([pt.lat, pt.lon], {
          radius: 7,
          fillColor: fill,
          color: '#FFFFFF',
          weight: 2,
          opacity: 1,
          fillOpacity: 0.94
        }).addTo(leafletMap);

        const windText = pt.windMs != null ? `바람 ${pt.windMs.toFixed(1)}m/s` : '바람 -';
        const tempText = pt.tempC != null ? `기온 ${pt.tempC.toFixed(1)}℃` : '기온 -';
        const extraText = activity === 'fishing' && pt.waveM != null
          ? `파고 ${pt.waveM.toFixed(2)}m`
          : (pt.pm25 != null ? `PM2.5 ${Math.round(pt.pm25)}` : '');

        const popupHtml = `
          <div class="map-popup-title">${escapeHtml(pt.name)}</div>
          <div class="map-popup-meta">${escapeHtml(pt.sidoName)} · ${labelByVerdict[pt.verdict] || '대기'} · ${windText} · ${tempText}${extraText ? ' · ' + extraText : ''}</div>
          <a class="map-popup-link" href="/v/${encodeURIComponent(pt.id)}/${encodeURIComponent(activity)}/now">상세 48시간 타임라인 보기 →</a>
        `;
        marker.bindPopup(popupHtml);
      }

      if ((sido || q) && latLngs.length > 0) {
        const bounds = window.L.latLngBounds(latLngs);
        leafletMap.fitBounds(bounds, { padding: [36, 36], maxZoom: 11 });
      }
    } catch {
      // Keep base map usable even if fetch fails
    }
  }

  function escapeHtml(str) {
    return String(str || '')
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;');
  }

  function loadFavorites() {
    try {
      const raw = window.localStorage.getItem(FAV_KEY);
      const parsed = raw ? JSON.parse(raw) : [];
      return Array.isArray(parsed) ? parsed : [];
    } catch {
      return [];
    }
  }

  function saveFavorites(list) {
    try {
      window.localStorage.setItem(FAV_KEY, JSON.stringify(list.slice(0, 12)));
    } catch {
      // ignore storage quota
    }
  }

  function syncFavoritesUi() {
    const favs = loadFavorites();
    const favIds = new Set(favs.map((f) => f.id));

    document.querySelectorAll('[data-fav-toggle]').forEach((btn) => {
      const id = btn.getAttribute('data-poi-id');
      btn.setAttribute('aria-pressed', favIds.has(id) ? 'true' : 'false');
    });

    const section = document.querySelector('[data-favorites-section]');
    const listEl = document.querySelector('[data-favorites-list]');
    if (!section || !listEl) return;

    if (favs.length === 0) {
      section.hidden = true;
      listEl.innerHTML = '';
      return;
    }

    const activity = listEl.getAttribute('data-activity') || 'hiking';
    section.hidden = false;
    listEl.innerHTML = favs.map((f) => `
      <a class="fav-chip" href="/v/${encodeURIComponent(f.id)}/${encodeURIComponent(activity)}/now">
        <span>${escapeHtml(f.name)}</span>
        <span class="fav-chip-sido">${escapeHtml(f.sido || '')}</span>
      </a>
    `).join('');
  }

  async function generateAndShareReportCard(btn) {
    const spot = btn.getAttribute('data-card-spot') || '아웃도어 포인트';
    const region = btn.getAttribute('data-card-region') || '';
    const activity = btn.getAttribute('data-card-activity') || '';
    const timeLabel = btn.getAttribute('data-card-time') || '';
    const verdict = btn.getAttribute('data-card-verdict') || 'GO';
    const summary = btn.getAttribute('data-card-summary') || '';
    const golden = btn.getAttribute('data-card-golden') || '';
    const wind = btn.getAttribute('data-card-wind') || '-';
    const temp = btn.getAttribute('data-card-temp') || '-';
    const thirdLabel = btn.getAttribute('data-card-third-label') || 'PM2.5';
    const thirdVal = btn.getAttribute('data-card-third-val') || '-';
    const tip = btn.getAttribute('data-card-tip') || '';
    const timelineCodes = (btn.getAttribute('data-card-timeline') || '').split(',').filter(Boolean);

    const canvas = document.createElement('canvas');
    canvas.width = 1080;
    canvas.height = 1350;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    const palette = verdict === 'GO'
      ? { bg: '#064E3B', card: '#065F46', accent: '#34D399', pill: '#10B981' }
      : verdict === 'CAUTION'
        ? { bg: '#78350F', card: '#92400E', accent: '#FBBF24', pill: '#F59E0B' }
        : { bg: '#7F1D1D', card: '#991B1B', accent: '#F87171', pill: '#EF4444' };

    // Background
    ctx.fillStyle = '#07131E';
    ctx.fillRect(0, 0, 1080, 1350);

    // Top verdict banner
    ctx.fillStyle = palette.bg;
    roundRect(ctx, 56, 56, 968, 520, 32);
    ctx.fill();

    ctx.fillStyle = '#CBD5E1';
    ctx.font = '700 32px Pretendard, "Malgun Gothic", sans-serif';
    ctx.fillText(`아웃도어 출발판정  ·  ${activity}  ·  ${timeLabel} 출발`, 104, 134);

    ctx.fillStyle = '#FFFFFF';
    ctx.font = '800 54px Pretendard, "Malgun Gothic", sans-serif';
    ctx.fillText(spot, 104, 212);

    ctx.fillStyle = '#E2E8F0';
    ctx.font = '600 30px Pretendard, "Malgun Gothic", sans-serif';
    ctx.fillText(region, 104, 260);

    ctx.fillStyle = palette.accent;
    ctx.font = '900 168px Pretendard, "Segoe UI", sans-serif';
    ctx.fillText(verdict, 100, 445);

    ctx.fillStyle = '#FFFFFF';
    ctx.font = '700 36px Pretendard, "Malgun Gothic", sans-serif';
    ctx.fillText(summary, 104, 522);

    // Metrics strip
    ctx.fillStyle = '#0F2030';
    roundRect(ctx, 56, 610, 968, 220, 28);
    ctx.fill();

    const cols = [
      { label: '풍속', value: wind },
      { label: '기온', value: temp },
      { label: thirdLabel, value: thirdVal }
    ];
    cols.forEach((c, idx) => {
      const cx = 104 + idx * 310;
      ctx.fillStyle = '#94A3B8';
      ctx.font = '600 28px Pretendard, "Malgun Gothic", sans-serif';
      ctx.fillText(c.label, cx, 682);
      ctx.fillStyle = '#FFFFFF';
      ctx.font = '800 52px Pretendard, "Segoe UI", sans-serif';
      ctx.fillText(c.value, cx, 762);
    });

    // 24h mini timeline strip
    ctx.fillStyle = '#0F2030';
    roundRect(ctx, 56, 864, 968, 210, 28);
    ctx.fill();

    ctx.fillStyle = '#E2E8F0';
    ctx.font = '700 30px Pretendard, "Malgun Gothic", sans-serif';
    ctx.fillText(golden || '향후 24시간 출발 판정 추이', 104, 932);

    if (timelineCodes.length > 0) {
      const gap = 8;
      const totalW = 872;
      const cellW = (totalW - gap * (timelineCodes.length - 1)) / timelineCodes.length;
      timelineCodes.forEach((code, idx) => {
        ctx.fillStyle = code === 'G' ? '#10B981' : code === 'C' ? '#F59E0B' : '#EF4444';
        roundRect(ctx, 104 + idx * (cellW + gap), 972, cellW, 56, 6);
        ctx.fill();
      });
    }

    // Briefing tip box
    ctx.fillStyle = '#132A40';
    roundRect(ctx, 56, 1108, 968, 178, 28);
    ctx.fill();

    ctx.fillStyle = '#38BDF8';
    ctx.font = '700 28px Pretendard, "Malgun Gothic", sans-serif';
    ctx.fillText('현장 브리핑 & 장비 가이드', 104, 1168);

    ctx.fillStyle = '#F1F5F9';
    ctx.font = '600 30px Pretendard, "Malgun Gothic", sans-serif';
    ctx.fillText((tip || '출발 전 현장 기상 변화를 확인하세요.').slice(0, 38), 104, 1226);

    const blob = await new Promise((resolve) => canvas.toBlob(resolve, 'image/png'));
    if (!blob) return;

    const file = new File([blob], `outdoor-report-${verdict.toLowerCase()}.png`, { type: 'image/png' });
    if (navigator.canShare && navigator.canShare({ files: [file] })) {
      try {
        await navigator.share({
          title: `[${verdict}] ${spot} ${activity}`,
          text: `${summary} ${golden}`.trim(),
          files: [file]
        });
        setStatus('[data-share-status]', '리포트 카드를 공유했습니다.');
        return;
      } catch (err) {
        if (err && err.name === 'AbortError') return;
      }
    }

    const dlUrl = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = dlUrl;
    a.download = `outdoor-${spot}-${verdict.toLowerCase()}.png`;
    document.body.appendChild(a);
    a.click();
    a.remove();
    window.setTimeout(() => URL.revokeObjectURL(dlUrl), 3000);
    setStatus('[data-share-status]', '단톡방 공유용 리포트 카드(PNG)를 저장했습니다.');
  }

  function roundRect(ctx, x, y, w, h, r) {
    ctx.beginPath();
    ctx.moveTo(x + r, y);
    ctx.arcTo(x + w, y, x + w, y + h, r);
    ctx.arcTo(x + w, y + h, x, y + h, r);
    ctx.arcTo(x, y + h, x, y, r);
    ctx.arcTo(x, y, x + w, y, r);
    ctx.closePath();
  }

  function urlBase64ToUint8Array(base64String) {
    const padding = '='.repeat((4 - (base64String.length % 4)) % 4);
    const base64 = (base64String + padding).replace(/-/g, '+').replace(/_/g, '/');
    const rawData = window.atob(base64);
    const output = new Uint8Array(rawData.length);
    for (let i = 0; i < rawData.length; i += 1) {
      output[i] = rawData.charCodeAt(i);
    }
    return output;
  }

  function bufferToBase64Url(buf) {
    const bytes = new Uint8Array(buf);
    let binary = '';
    for (let i = 0; i < bytes.byteLength; i += 1) {
      binary += String.fromCharCode(bytes[i]);
    }
    return window.btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  }

  function showOnboardingIfNeeded() {
    const ua = window.navigator.userAgent;
    const isKakao = /KAKAOTALK/i.test(ua);
    const isIos = /iPhone|iPad|iPod/i.test(ua);
    const isAndroid = /Android/i.test(ua);

    const kakaoModal = document.querySelector('[data-kakao-modal]');
    if (kakaoModal && isKakao && window.localStorage.getItem(KAKAO_KEY) !== '1') {
      const openLink = kakaoModal.querySelector('[data-kakao-external]');
      if (openLink) {
        const currentUrl = window.location.href;
        if (isAndroid) {
          const stripped = currentUrl.replace(/^https?:\/\//i, '');
          const scheme = window.location.protocol.replace(':', '');
          openLink.setAttribute('href', `intent://${stripped}#Intent;scheme=${scheme};package=com.android.chrome;end`);
          openLink.textContent = '1단계: Chrome으로 외부 열기';
        } else if (isIos) {
          openLink.setAttribute('href', `kakaotalk://web/openExternal?url=${encodeURIComponent(currentUrl)}`);
          openLink.textContent = '1단계: Safari로 외부 열기';
        } else {
          openLink.setAttribute('href', currentUrl);
        }
      }
      kakaoModal.hidden = false;
      return;
    }

    const sheet = document.querySelector('[data-ios-a2hs]');
    if (!sheet) return;
    const isSafari = /Safari/i.test(ua) && !/CriOS|FxiOS|EdgiOS|KAKAOTALK/i.test(ua);
    const isStandalone = window.navigator.standalone === true ||
      window.matchMedia('(display-mode: standalone)').matches;
    const dismissed = window.localStorage.getItem(A2HS_KEY) === '1';

    if (isIos && isSafari && !isStandalone && !dismissed) {
      sheet.hidden = false;
    }
  }

  function setStatus(selector, message) {
    const el = document.querySelector(selector);
    if (el) {
      el.textContent = message;
    }
  }

  function bootPage() {
    showOnboardingIfNeeded();
    syncFavoritesUi();
    initMapIfPresent();
  }

  function selectTimelineCell(cell) {
    setStatus('[data-timeline-readout]', cell.getAttribute('data-detail') || '');
    const strip = cell.closest('.heat-strip');
    if (strip) {
      strip.querySelectorAll('[data-timeline-cell].is-selected').forEach((el) => el.classList.remove('is-selected'));
    }
    cell.classList.add('is-selected');
    const chartX = cell.getAttribute('data-chart-x');
    const cursor = document.querySelector('[data-chart-cursor]');
    if (chartX && cursor) {
      cursor.setAttribute('x1', chartX);
      cursor.setAttribute('x2', chartX);
    }
  }

  document.addEventListener('pointerover', (event) => {
    const cell = event.target.closest('[data-timeline-cell]');
    if (cell) {
      selectTimelineCell(cell);
    }
  });

  document.addEventListener('click', async (event) => {
    const themeBtn = event.target.closest('[data-theme-toggle]');
    if (themeBtn) {
      applyTheme(isDarkMode() ? 'light' : 'dark');
      return;
    }

    const cell = event.target.closest('[data-timeline-cell]');
    if (cell) {
      selectTimelineCell(cell);
      return;
    }

    const favBtn = event.target.closest('[data-fav-toggle]');
    if (favBtn) {
      event.preventDefault();
      const id = favBtn.getAttribute('data-poi-id');
      const name = favBtn.getAttribute('data-poi-name') || id;
      const sido = favBtn.getAttribute('data-poi-sido') || '';
      if (!id) return;

      const favs = loadFavorites();
      const exists = favs.some((f) => f.id === id);
      const next = exists ? favs.filter((f) => f.id !== id) : [{ id, name, sido }, ...favs];
      saveFavorites(next);
      syncFavoritesUi();
      return;
    }

    const cardBtn = event.target.closest('[data-share-card]');
    if (cardBtn) {
      event.preventDefault();
      await generateAndShareReportCard(cardBtn);
      return;
    }

    const geoBtn = event.target.closest('[data-geo-locate]');
    if (geoBtn) {
      event.preventDefault();
      if (!navigator.geolocation) {
        setStatus('[data-geo-status]', '이 브라우저는 위치 조회를 지원하지 않습니다.');
        return;
      }
      const activity = geoBtn.getAttribute('data-activity') || 'hiking';
      setStatus('[data-geo-status]', '현재 위치에서 가장 가까운 포인트를 찾는 중입니다.');
      navigator.geolocation.getCurrentPosition(
        (pos) => {
          const lat = pos.coords.latitude.toFixed(5);
          const lon = pos.coords.longitude.toFixed(5);
          window.location.assign(`/?lat=${lat}&lon=${lon}&activity=${encodeURIComponent(activity)}`);
        },
        () => {
          setStatus('[data-geo-status]', '위치 권한이 거부되어 지도 또는 목록에서 선택해 주세요.');
        },
        { enableHighAccuracy: false, timeout: 8000, maximumAge: 300000 }
      );
      return;
    }

    const shareBtn = event.target.closest('[data-share]');
    if (shareBtn) {
      event.preventDefault();
      const title = shareBtn.getAttribute('data-share-title') || document.title;
      const text = shareBtn.getAttribute('data-share-text') || '';
      const url = shareBtn.getAttribute('data-share-url') || window.location.href;

      if (navigator.share) {
        try {
          await navigator.share({ title, text, url });
          setStatus('[data-share-status]', '링크를 공유했습니다.');
          return;
        } catch (err) {
          if (err && err.name === 'AbortError') return;
        }
      }

      if (navigator.clipboard && navigator.clipboard.writeText) {
        try {
          await navigator.clipboard.writeText(`${text}\n${url}`.trim());
          setStatus('[data-share-status]', '판정 요약과 링크를 클립보드에 복사했습니다.');
          return;
        } catch {
          // fallback below
        }
      }
      setStatus('[data-share-status]', '브라우저 주소창에서 링크를 복사해 공유해 주세요.');
      return;
    }

    const pushBtn = event.target.closest('[data-push-subscribe]');
    if (pushBtn) {
      event.preventDefault();
      if (!('Notification' in window) || !('serviceWorker' in navigator) || !('PushManager' in window)) {
        setStatus('[data-push-status]', '이 브라우저에서는 웹 푸시를 지원하지 않습니다. iOS는 홈 화면에 추가 후 실행해 주세요.');
        return;
      }

      try {
        const keyResp = await fetch('/api/push/vapid-public-key');
        const keyData = await keyResp.json();
        if (!keyData.enabled || !keyData.publicKey) {
          setStatus('[data-push-status]', '서버에 VAPID 키가 준비되지 않았습니다.');
          return;
        }

        const permission = await Notification.requestPermission();
        if (permission !== 'granted') {
          setStatus('[data-push-status]', '알림 권한이 허용되지 않았습니다.');
          return;
        }

        const reg = await navigator.serviceWorker.ready;
        const subscription = await reg.pushManager.subscribe({
          userVisibleOnly: true,
          applicationServerKey: urlBase64ToUint8Array(keyData.publicKey)
        });

        const p256dh = subscription.getKey('p256dh');
        const auth = subscription.getKey('auth');
        if (!p256dh || !auth) {
          setStatus('[data-push-status]', '푸시 암호화 키를 생성하지 못했습니다.');
          return;
        }

        const resp = await fetch('/api/push/subscribe', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({
            endpoint: subscription.endpoint,
            p256dh: bufferToBase64Url(p256dh),
            auth: bufferToBase64Url(auth),
            spotId: pushBtn.getAttribute('data-spot-id'),
            activity: pushBtn.getAttribute('data-activity')
          })
        });

        if (resp.ok) {
          setStatus('[data-push-status]', 'GO / NO-GO 전환 알림이 등록되었습니다.');
        } else {
          setStatus('[data-push-status]', '알림 등록 요청에 실패했습니다.');
        }
      } catch {
        setStatus('[data-push-status]', '알림 등록 중 오류가 발생했습니다.');
      }
      return;
    }

    const dismissIos = event.target.closest('[data-ios-dismiss]');
    if (dismissIos) {
      const sheet = document.querySelector('[data-ios-a2hs]');
      if (sheet) sheet.hidden = true;
      window.localStorage.setItem(A2HS_KEY, '1');
      return;
    }

    const dismissKakao = event.target.closest('[data-kakao-dismiss]');
    if (dismissKakao) {
      const modal = document.querySelector('[data-kakao-modal]');
      if (modal) modal.hidden = true;
      window.localStorage.setItem(KAKAO_KEY, '1');
    }
  });

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', bootPage);
  } else {
    bootPage();
  }

  // Re-run after Blazor Static SSR enhanced navigation
  if (window.Blazor && typeof window.Blazor.addEventListener === 'function') {
    window.Blazor.addEventListener('enhancedload', bootPage);
  } else {
    window.addEventListener('load', () => {
      if (window.Blazor && typeof window.Blazor.addEventListener === 'function') {
        window.Blazor.addEventListener('enhancedload', bootPage);
      }
    });
  }
})();
