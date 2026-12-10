(() => {
  'use strict';

  function connectionUrl(text) {
    let url;
    try { url = new URL(text.trim()); } catch (_) { return null; }
    const octets = url.hostname.split('.').map(Number);
    const privateAddress = /^\d+\.\d+\.\d+\.\d+$/.test(url.hostname)
      && octets.every(part => Number.isInteger(part) && part >= 0 && part <= 255)
      && (octets[0] === 10 || octets[0] === 127
        || (octets[0] === 172 && octets[1] >= 16 && octets[1] <= 31)
        || (octets[0] === 192 && octets[1] === 168));
    if (!privateAddress || !['http:', 'https:'].includes(url.protocol)
      || url.username || url.password || url.pathname !== '/' || url.search
      || url.port === '0' || (url.hash && !/^#token=[a-f\d]{64}$/i.test(url.hash))) return null;
    return url.href;
  }

  async function readPhoto(file) {
    if (!file.type.startsWith('image/') || file.size > 20 * 1024 * 1024)
      throw new Error('Elige una foto del QR de hasta 20 MB.');
    if (typeof window.jsQR !== 'function')
      throw new Error('No se cargó el lector QR. Reconecta y vuelve a abrir el mando.');
    const source = URL.createObjectURL(file);
    try {
      const photo = new Image();
      await new Promise((resolve, reject) => {
        photo.onload = resolve;
        photo.onerror = () => reject(new Error('No se pudo leer la foto. Inténtalo de nuevo.'));
        photo.src = source;
      });
      const canvas = document.createElement('canvas');
      const context = canvas.getContext('2d', { willReadFrequently: true });
      // Bound camera-photo memory use; retry at higher resolution for a smaller QR.
      for (const size of [1000, 2000]) {
        const scale = Math.min(1, size / Math.max(photo.naturalWidth, photo.naturalHeight));
        canvas.width = Math.max(1, Math.round(photo.naturalWidth * scale));
        canvas.height = Math.max(1, Math.round(photo.naturalHeight * scale));
        context.drawImage(photo, 0, 0, canvas.width, canvas.height);
        const pixels = context.getImageData(0, 0, canvas.width, canvas.height);
        const code = window.jsQR(pixels.data, pixels.width, pixels.height, { inversionAttempts: 'attemptBoth' });
        if (code) return code.data;
        if (scale === 1) break;
      }
      throw new Error('No se encontró un QR. Acércate y vuelve a intentarlo.');
    } finally { URL.revokeObjectURL(source); }
  }

  function attach({ button, input, status }) {
    let busy = false;
    function message(text) { status.textContent = text; status.hidden = !text; }
    button.addEventListener('click', () => {
      if (busy) return;
      message(''); input.value = '';
      // Native photo capture works on the local HTTP connection; getUserMedia does not.
      input.click();
    });
    input.addEventListener('cancel', () => message(''));
    input.addEventListener('change', async () => {
      const file = input.files?.[0];
      if (!file || busy) return;
      busy = true; button.disabled = true; message('Leyendo QR…');
      try {
        const target = connectionUrl(await readPhoto(file));
        if (!target) throw new Error('Ese QR no es un enlace local de Luxon.');
        message('Conectando…');
        location.assign(target);
      } catch (error) {
        message(error instanceof Error ? error.message : 'No se pudo leer el QR. Inténtalo de nuevo.');
      } finally {
        busy = false; button.disabled = false; input.value = '';
      }
    });
  }

  window.LuxonQrScanner = window.ElevaQrScanner = { attach };
})();
