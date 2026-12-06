(() => {
  const A2HS_KEY = 'outdoor_ios_a2hs_dismissed';

  if ('serviceWorker' in navigator) {
    window.addEventListener('load', () => {
      navigator.serviceWorker.register('/sw.js').catch(() => {});
    });
  }

  function showIosPromptIfNeeded() {
    const sheet = document.querySelector('[data-ios-a2hs]');
    if (!sheet) return;
    const ua = window.navigator.userAgent;
    const isIos = /iPhone|iPad|iPod/i.test(ua);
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

  document.addEventListener('click', async (event) => {
    const geoBtn = event.target.closest('[data-geo-locate]');
    if (geoBtn) {
      event.preventDefault();
      if (!navigator.geolocation) {
        setStatus('[data-geo-status]', '이 브라우저는 위치 조회를 지원하지 않습니다.');
        return;
      }
      const activity = geoBtn.getAttribute('data-activity') || 'hiking';
      setStatus('[data-geo-status]', '현재 위치에서 가장 가까운 거점을 찾는 중입니다.');
      navigator.geolocation.getCurrentPosition(
        (pos) => {
          const lat = pos.coords.latitude.toFixed(5);
          const lon = pos.coords.longitude.toFixed(5);
          window.location.assign(`/?lat=${lat}&lon=${lon}&activity=${encodeURIComponent(activity)}`);
        },
        () => {
          setStatus('[data-geo-status]', '위치 권한이 거부되어 아래 목록에서 거점을 선택해 주세요.');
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
          setStatus('[data-share-status]', '공유를 완료했습니다.');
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

    const dismissBtn = event.target.closest('[data-ios-dismiss]');
    if (dismissBtn) {
      const sheet = document.querySelector('[data-ios-a2hs]');
      if (sheet) sheet.hidden = true;
      window.localStorage.setItem(A2HS_KEY, '1');
    }
  });

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', showIosPromptIfNeeded);
  } else {
    showIosPromptIfNeeded();
  }
})();
