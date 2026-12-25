'use strict';
(() => {
  const french = new URLSearchParams(location.search).get('lang') === 'fr';
  const lang = french ? {
    title: 'Planetary Expeditions | Vue TV locale',
    instructions: "Choisis Fenêtre, puis Planetary Expeditions. Vérifie l'aperçu avant d'ouvrir le menu Caster de Chrome : Sources > Caster l'onglet, puis sélectionne ta TV. Le PC et le Chromecast doivent être sur le même réseau local.",
    choose: 'Choisir la fenêtre',
    stop: "Arrêter l'aperçu",
    preview: 'Aperçu de la fenêtre sélectionnée',
    picker: 'Dans Chrome, choisis uniquement la fenêtre Planetary Expeditions.',
    reject: "Partage refusé : sélectionne une seule fenêtre, jamais tout l'écran ou un onglet.",
    ended: 'Le partage de la fenêtre est terminé.',
    live: "Aperçu actif, sans audio. Si c'est bien Planetary, caste cet onglet avec Chrome.",
    canceled: 'Aucun aperçu : sélection annulée ou capture non disponible dans Chrome.',
    stopped: 'Aperçu arrêté. Arrête aussi le cast dans Chrome.',
    unloaded: 'Aperçu arrêté.',
    ready: 'Prêt : aucun partage actif.',
    unavailable: "Capture de fenêtre indisponible ici. Essaie Chrome à jour. Ne partage pas tout l'écran par défaut."
  } : {
    title: 'Planetary Expeditions | Local TV',
    instructions: "Choose Window, then Planetary Expeditions. Verify the preview before opening Chrome's Cast menu: Sources > Cast tab, then select your TV. The PC and Chromecast must be on the same local network.",
    choose: 'Choose the window',
    stop: 'Stop preview',
    preview: 'Preview of the selected window',
    picker: 'In Chrome, choose only the Planetary Expeditions window.',
    reject: 'Sharing refused: select one window, never the whole screen or a tab.',
    ended: 'Window sharing has ended.',
    live: "Preview active, without audio. If this is Planetary, cast this tab with Chrome.",
    canceled: 'No preview: selection canceled or capture unavailable in Chrome.',
    stopped: 'Preview stopped. Stop casting in Chrome as well.',
    unloaded: 'Preview stopped.',
    ready: 'Ready: no sharing active.',
    unavailable: 'Window capture unavailable here. Try an up-to-date Chrome. Never share the whole screen by default.'
  };
  document.documentElement.lang = french ? 'fr' : 'en';
  document.title = lang.title;
  const choose = document.getElementById('choose');
  const stop = document.getElementById('stop');
  const status = document.getElementById('status');
  const preview = document.getElementById('preview');
  document.getElementById('title').textContent = lang.title;
  document.getElementById('instructions').textContent = lang.instructions;
  choose.textContent = lang.choose;
  stop.textContent = lang.stop;
  preview.setAttribute('aria-label', lang.preview);
  const supported = isSecureContext && typeof navigator.mediaDevices?.getDisplayMedia === 'function';
  let stream = null;
  let generation = 0;

  function release(value) { value?.getTracks().forEach(track => track.stop()); }
  function reset(message) {
    ++generation;
    release(stream);
    stream = null;
    preview.srcObject = null;
    preview.hidden = true;
    choose.disabled = !supported;
    stop.disabled = true;
    status.textContent = message;
  }

  choose.addEventListener('click', async () => {
    if (!supported || choose.disabled) return;
    const started = ++generation;
    let choice;
    choose.disabled = true;
    stop.disabled = false;
    status.textContent = lang.picker;
    try {
      choice = await navigator.mediaDevices.getDisplayMedia({
        audio: false,
        video: {displaySurface: 'window', frameRate: {ideal: 30, max: 30}},
        monitorTypeSurfaces: 'exclude',
        selfBrowserSurface: 'exclude',
        surfaceSwitching: 'exclude'
      });
      if (started !== generation) { release(choice); return; }
      const [video, extra] = choice.getVideoTracks();
      // Browser picker hints are not a security boundary. Never attach a screen,
      // browser tab, unknown surface, multiple video tracks or audio to the preview.
      if (!video || extra || video.readyState !== 'live' ||
          video.getSettings().displaySurface !== 'window' || choice.getAudioTracks().length) {
        release(choice);
        reset(lang.reject);
        return;
      }
      stream = choice;
      video.addEventListener('ended', () => {
        if (stream === choice) reset(lang.ended);
      }, {once: true});
      preview.muted = true;
      preview.srcObject = choice;
      await preview.play();
      if (started !== generation) return;
      preview.hidden = false;
      status.textContent = lang.live;
    } catch {
      if (started !== generation) { release(choice); return; }
      if (choice !== stream) release(choice);
      reset(lang.canceled);
    }
  });

  stop.addEventListener('click', () => reset(lang.stopped));
  window.addEventListener('pagehide', () => reset(lang.unloaded));
  reset(supported ? lang.ready : lang.unavailable);
})();
