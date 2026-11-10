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
let wakeLock = null;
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
  keepAwake(true);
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
        const vw = video.videoWidth || 640, vh = video.videoHeight || 480;
        const side = Math.min(vw, vh);                       // cuadro central: es donde está el marco guía
        const out = Math.min(520, side);
        canvas.width = out; canvas.height = out;
        ctx.drawImage(video, (vw - side) / 2, (vh - side) / 2, side, side, 0, 0, out, out);
        const img = ctx.getImageData(0, 0, out, out);
        let r = jsQR(img.data, img.width, img.height, { inversionAttempts: 'dontInvert' });
        if (!r) r = jsQR(img.data, img.width, img.height, { inversionAttempts: 'onlyInvert' });
        if (r) text = r.data;
      }
      const now = Date.now();
      if (text && (text !== last || now - lastAt > 2500)) {
        last = text; lastAt = now;
        await ref.invokeMethodAsync('OnCode', text);
      }
    } catch { /* un cuadro fallido no detiene el escáner */ }
    busy = false;
  }, 150);
  return 'disponible';
}

export function stopScan() {
  if (timer) { clearInterval(timer); timer = null; }
  if (stream) { stream.getTracks().forEach((t) => t.stop()); stream = null; }
  keepAwake(false);
}

// ---- Linterna, vibración y pantalla encendida ----
export function torchSupported() {
  try {
    const t = stream && stream.getVideoTracks()[0];
    return !!(t && t.getCapabilities && t.getCapabilities().torch);
  } catch { return false; }
}

export async function setTorch(on) {
  try {
    const t = stream && stream.getVideoTracks()[0];
    if (!t) return false;
    await t.applyConstraints({ advanced: [{ torch: !!on }] });
    return true;
  } catch { return false; }
}

export function vibrate(ms) { try { if (navigator.vibrate) navigator.vibrate(ms || 60); } catch { } }

export async function keepAwake(on) {
  try {
    if (on && 'wakeLock' in navigator) { wakeLock = await navigator.wakeLock.request('screen'); }
    else if (wakeLock) { await wakeLock.release(); wakeLock = null; }
  } catch { /* no soportado o denegado */ }
}

// ---- Avisos locales (la app abierta o en segundo plano) ----
export function pageHidden() { return document.visibilityState !== 'visible'; }

export function notificationState() { return 'Notification' in window ? Notification.permission : 'unsupported'; }

export async function requestNotifications() {
  if (!('Notification' in window)) return 'unsupported';
  try { return await Notification.requestPermission(); } catch { return 'denied'; }
}

export async function notify(title, body, url) {
  if (!('Notification' in window) || Notification.permission !== 'granted') return false;
  try {
    const reg = 'serviceWorker' in navigator ? await navigator.serviceWorker.getRegistration() : null;
    const opts = { body: body || '', icon: '/icon-192.png', badge: '/icon-192.png', tag: 'upark', data: { url: url || '/avisos' } };
    if (reg && reg.showNotification) await reg.showNotification(title, opts); else new Notification(title, opts);
    return true;
  } catch { return false; }
}

// ---- Instalación como app (PWA) ----
export function installInfo() {
  const ua = navigator.userAgent || '';
  const standalone = window.matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
  return { canPrompt: !!window.__installPrompt, ios: /iphone|ipad|ipod/i.test(ua), standalone };
}

export async function promptInstall() {
  const p = window.__installPrompt;
  if (!p) return 'no_disponible';
  p.prompt();
  const r = await p.userChoice;
  window.__installPrompt = null;
  return r.outcome;
}

// ---- Utilidades ----
export function printPage() { window.print(); }
export function focusById(id) { const el = document.getElementById(id); if (el) el.focus(); }
export function scrollToTop() { window.scrollTo({ top: 0 }); }
export function reload() { window.location.reload(); }
export function openTel(number) { window.location.href = 'tel:' + number; }
export async function copyText(text) { try { await navigator.clipboard.writeText(text); return true; } catch { return false; } }
