// Interoperabilidad con el navegador / WebView. Sin eval ni código dinámico (compatible con CSP estricta).
const PREFIX = 'upark:';

export const storage = {
  get: (k) => { try { return localStorage.getItem(PREFIX + k); } catch { return null; } },
  set: (k, v) => { try { localStorage.setItem(PREFIX + k, v); } catch { /* almacenamiento lleno o bloqueado */ } },
  remove: (k) => { try { localStorage.removeItem(PREFIX + k); } catch { } },
};

// ---- Conectividad ----
export function initConnectivity(ref) {
  const f = () => ref.invokeMethodAsync('OnChanged', navigator.onLine);
  window.addEventListener('online', f);
  window.addEventListener('offline', f);
  return navigator.onLine;
}

// ---- Ubicación (solo al confirmar llegada o reportar; no se guarda el recorrido) ----
export function getPosition(timeoutMs) {
  return new Promise((resolve) => {
    if (!('geolocation' in navigator)) { resolve({ ok: false, error: 'no_disponible' }); return; }
    navigator.geolocation.getCurrentPosition(
      (p) => resolve({ ok: true, lat: p.coords.latitude, lng: p.coords.longitude, acc: p.coords.accuracy }),
      (e) => resolve({ ok: false, error: e.code === 1 ? 'denegada' : e.code === 3 ? 'tiempo' : 'no_disponible' }),
      { enableHighAccuracy: true, timeout: timeoutMs || 15000, maximumAge: 0 });
  });
}

export async function locationPermission() {
  try {
    if (!navigator.permissions) return 'prompt';
    return (await navigator.permissions.query({ name: 'geolocation' })).state;
  } catch { return 'prompt'; }
}

// ---- Cámara y lectura de QR ----
let stream = null;
let timer = null;
let jsqrPromise = null;

function loadJsQr() {
  if (window.jsQR) return Promise.resolve(window.jsQR);
  if (!jsqrPromise) {
    jsqrPromise = new Promise((resolve, reject) => {
      const s = document.createElement('script');
      s.src = '_content/Upark.Shared/lib/jsqr/jsQR.js';
      s.onload = () => resolve(window.jsQR);
      s.onerror = reject;
      document.head.appendChild(s);
    });
  }
  return jsqrPromise;
}

export async function cameraStatus() {
  if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) return 'no_disponible';
  try {
    if (navigator.permissions) {
      const r = await navigator.permissions.query({ name: 'camera' });
      if (r.state === 'denied') return 'denegada';
    }
  } catch { /* Safari no soporta consultar el permiso de cámara */ }
  return 'disponible';
}

export async function startScan(videoId, ref) {
  stopScan();
  const video = document.getElementById(videoId);
  if (!video || !navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) return 'no_disponible';
  try {
    stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' } }, audio: false });
  } catch (e) {
    return e && (e.name === 'NotAllowedError' || e.name === 'SecurityError') ? 'denegada' : 'no_disponible';
  }
  video.srcObject = stream;
  video.setAttribute('playsinline', 'true');
  video.muted = true;
  try { await video.play(); } catch { /* el usuario puede tocar para reproducir */ }

  let detector = null;
  if ('BarcodeDetector' in window) {
    try { detector = new window.BarcodeDetector({ formats: ['qr_code'] }); } catch { detector = null; }
  }
  const jsQR = detector ? null : await loadJsQr();
  const canvas = document.createElement('canvas');
  const ctx = canvas.getContext('2d', { willReadFrequently: true });
  let last = '';
  let lastAt = 0;
  let busy = false;

  timer = setInterval(async () => {
    if (busy || video.readyState < 2) return;
    busy = true;
    try {
      let text = null;
      if (detector) {
        const codes = await detector.detect(video);
        if (codes.length) text = codes[0].rawValue;
      } else if (jsQR) {
        const scale = Math.min(1, 640 / (video.videoWidth || 640));
        canvas.width = Math.round((video.videoWidth || 640) * scale);
        canvas.height = Math.round((video.videoHeight || 480) * scale);
        ctx.drawImage(video, 0, 0, canvas.width, canvas.height);
        const img = ctx.getImageData(0, 0, canvas.width, canvas.height);
        const r = jsQR(img.data, img.width, img.height, { inversionAttempts: 'dontInvert' });
        if (r) text = r.data;
      }
      const now = Date.now();
      if (text && (text !== last || now - lastAt > 2500)) {
        last = text; lastAt = now;
        await ref.invokeMethodAsync('OnCode', text);
      }
    } catch { /* un cuadro fallido no detiene el escáner */ }
    busy = false;
  }, 250);
  return 'disponible';
}

export function stopScan() {
  if (timer) { clearInterval(timer); timer = null; }
  if (stream) { stream.getTracks().forEach((t) => t.stop()); stream = null; }
}

// ---- Utilidades ----
export function printPage() { window.print(); }
export function focusById(id) { const el = document.getElementById(id); if (el) el.focus(); }
export function scrollToTop() { window.scrollTo({ top: 0 }); }
export function reload() { window.location.reload(); }
export function openTel(number) { window.location.href = 'tel:' + number; }
export async function copyText(text) { try { await navigator.clipboard.writeText(text); return true; } catch { return false; } }
