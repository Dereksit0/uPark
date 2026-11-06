// Registro del service worker (PWA). Archivo propio para poder usar CSP sin scripts en línea.
if ('serviceWorker' in navigator) {
  navigator.serviceWorker.register('service-worker.js', { updateViaCache: 'none' }).catch(function () { /* sin PWA */ });
}
document.addEventListener('click', function (e) {
  var t = e.target;
  if (t && t.classList && t.classList.contains('dismiss')) {
    var ui = document.getElementById('blazor-error-ui');
    if (ui) ui.style.display = 'none';
  }
});
