(() => {
  const A2HS_KEY = 'outdoor_ios_a2hs_dismissed';
  const KAKAO_KEY = 'outdoor_kakao_modal_dismissed';

  if ('serviceWorker' in navigator) {
    window.addEventListener('load', () => {
      navigator.serviceWorker.register('/sw.js').catch(() => {});
    });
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
          setStatus('[data-push-status]', '서버에 VAPID 키가 아직 설정되지 않았습니다.');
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
    document.addEventListener('DOMContentLoaded', showOnboardingIfNeeded);
  } else {
    showOnboardingIfNeeded();
  }
})();
