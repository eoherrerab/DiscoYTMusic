namespace DiscoYTMusic
{
    /// <summary>
    /// JavaScript run inside the YouTube Music page. Each script returns a value (usually a JSON string) to the mod.
    /// These depend on YouTube Music's page structure; the self-check (<see cref="DiagJs"/>) turns the mod off if the
    /// essential parts disappear.
    /// </summary>
    internal static class PlayerScripts
    {
        /// <summary>YouTube Music home page.</summary>
        internal const string HomeUrl = @"https://music.youtube.com/";

        /// <summary>Google sign-in that returns to YouTube Music.</summary>
        internal const string SignInUrl = @"https://accounts.google.com/ServiceLogin?service=youtube&passive=true&continue=https%3A%2F%2Fwww.youtube.com%2Fsignin%3Faction_handle_signin%3Dtrue%26app%3Ddesktop%26next%3Dhttps%253A%252F%252Fmusic.youtube.com%252F";

        /// <summary>True once the YouTube Music app has loaded in the tab.</summary>
        internal const string AppReadyJs = @"(() => JSON.stringify({ ready: document.readyState === 'complete' && !!document.querySelector('ytmusic-app'), url: location.href }))()";

        /// <summary>Player state for <see cref="PlayerSnapshot"/>. Also dismisses the "Are you still there?" pause dialog.</summary>
        internal const string StateJs = @"(() => {
  try { const b = document.querySelector('ytmusic-you-there-renderer button, ytmusic-you-there-renderer tp-yt-paper-button'); if (b) { b.click(); window.__dymYouThere = (window.__dymYouThere || 0) + 1; } } catch (e) {}
  let loggedIn = null; try { if (window.ytcfg && ytcfg.get && location.host === 'music.youtube.com') loggedIn = !!ytcfg.get('LOGGED_IN'); } catch (e) {}
  const p = document.querySelector('#movie_player');
  const bar = document.querySelector('ytmusic-player-bar');
  if (!p || typeof p.getPlayerState !== 'function') return JSON.stringify({ ready: false, loggedIn, url: location.href });
  const d = (p.getVideoData && p.getVideoData()) || {};
  return JSON.stringify({ ready: true, state: p.getPlayerState(), title: d.title || '', author: d.author || '', videoId: d.video_id || '',
    volume: p.getVolume ? p.getVolume() : -1, muted: !!(p.isMuted && p.isMuted()), shuffle: !!(bar && bar.hasAttribute('shuffle-on')),
    loggedIn, ad: !!(p.classList && p.classList.contains('ad-showing')), url: location.href,
    time: p.getCurrentTime ? p.getCurrentTime() : 0, duration: p.getDuration ? p.getDuration() : 0, live: !!d.isLive,
    youThere: window.__dymYouThere || 0 });
})()";

        /// <summary>Next song (the player bar's own button, so YouTube Music handles the queue).</summary>
        internal const string NextJs = @"(() => { window.__dymKeepPaused = false; const b = document.querySelector('.next-button.ytmusic-player-bar'); if (b) { b.click(); return 'ok'; } return 'missing'; })()";

        /// <summary>Previous song (restarts the song if it has played for a few seconds, like YouTube Music).</summary>
        internal const string PrevJs = @"(() => { window.__dymKeepPaused = false; const b = document.querySelector('.previous-button.ytmusic-player-bar'); if (b) { b.click(); return 'ok'; } return 'missing'; })()";

        /// <summary>Play/pause.</summary>
        internal const string ToggleJs = @"(() => { const p = document.querySelector('#movie_player'); const s = p.getPlayerState(); if (s === 1 || s === 3) p.pauseVideo(); else { window.__dymKeepPaused = false; if (p.isMuted && p.isMuted()) p.unMute(); p.playVideo(); } return 'ok'; })()";

        /// <summary>Play (unmuting first if YouTube muted the player).</summary>
        internal const string PlayJs = @"(() => { window.__dymKeepPaused = false; const p = document.querySelector('#movie_player'); if (!p) return 'missing'; if (p.isMuted && p.isMuted()) p.unMute(); p.playVideo(); return 'ok'; })()";

        /// <summary>The current song again from its start (picking the song that is playing, like the game does).</summary>
        internal const string RestartJs = @"(() => { window.__dymKeepPaused = false; const p = document.querySelector('#movie_player'); if (!p) return 'missing'; p.seekTo(0, true); p.playVideo(); return 'ok'; })()";

        /// <summary>Pause.</summary>
        internal const string PauseJs = @"(() => { const p = document.querySelector('#movie_player'); if (!p) return 'missing'; p.pauseVideo(); return 'ok'; })()";

        /// <summary>
        /// Pause and go back to the start of the song (playlist opened during the loading screen, or made ready for
        /// the next visit to the club). During an advertisement only the pause is asked (YouTube Music may let the ad
        /// run on, silent here); the song after it is still kept at its start.
        /// </summary>
        internal const string PauseRewindJs = @"(() => { const p = document.querySelector('#movie_player'); if (!p) return 'missing';
  window.__dymKeepPaused = true;
  const ad = () => !!(p.classList && p.classList.contains('ad-showing'));
  const v = document.querySelector('video');
  if (v && !v.__dymKeepGuard) {
    // YouTube Music may start the song by itself (once buffered, or when an ad ends): until the mod says play, it
    // stays at its start.
    v.__dymKeepGuard = true;
    v.addEventListener('play', () => { if (window.__dymKeepPaused && !ad()) { v.pause(); v.currentTime = 0; } });
  }
  p.pauseVideo(); if (!ad()) p.seekTo(0, true); return 'ok'; })()";

        /// <summary>Shuffles the play queue.</summary>
        internal const string ShuffleJs = @"(() => { const b = document.querySelector('ytmusic-player-bar'); if (b && b.queue && b.queue.shuffle) { b.queue.shuffle(); return 'ok'; } return 'missing'; })()";

        /// <summary>Player volume (0-100). Format argument {0}: the volume.</summary>
        internal const string VolumeJs = @"(() => {{ const v = {0}; const p = document.querySelector('#movie_player'); if (p && p.isMuted && p.isMuted()) p.unMute(); const b = document.querySelector('ytmusic-player-bar'); if (b && b.updateVolume) {{ b.updateVolume(v); return 'ok'; }} if (p) {{ p.setVolume(v); return 'fallback'; }} return 'missing'; }})()";

        /// <summary>Plays a song of the current queue. Format argument {0}: the video id (JSON string). Returns 'missing' if it is not in the loaded queue.</summary>
        internal const string PlayTrackJs = @"(() => {{ window.__dymKeepPaused = false; const id = {0};
  const items = [...document.querySelectorAll('ytmusic-player-queue-item')];
  const el = items.find(e => {{ const d = e.data || (e.__data && e.__data.data) || {{}}; const r = d.playlistPanelVideoRenderer || (d.playlistPanelVideoWrapperRenderer && d.playlistPanelVideoWrapperRenderer.primaryRenderer && d.playlistPanelVideoWrapperRenderer.primaryRenderer.playlistPanelVideoRenderer) || d; return r.videoId === id; }});
  if (!el) return 'missing';
  const b = el.querySelector('ytmusic-play-button-renderer, #play-button');
  (b || el).click(); return 'ok'; }})()";

        /// <summary>
        /// Turns off YouTube Music's "Autoplay" switch (top of the Up next queue; YouTube Music remembers it), so it
        /// does not go on with songs of its own choosing when the playlist ends. Found without depending on the page
        /// language, in this order:
        /// 1. by the page's own data behind the switch (internal names such as "automix" / "autoplay", always English);
        /// 2. as the only switch in the Up next queue;
        /// 3. by its label, in the game's languages (last resort).
        /// Returns 'turned-off|how|element', 'off|how|element' or 'missing' (the switch shows once the queue is built).
        /// </summary>
        internal const string AutoplayOffJs = @"(() => {
  const SWITCHES = 'tp-yt-paper-toggle-button, [role=""switch""], button[aria-pressed], input[type=""checkbox""]';
  const isOn = el => el.hasAttribute('checked') || el.hasAttribute('active') || el.checked === true
    || el.getAttribute('aria-pressed') === 'true' || el.getAttribute('aria-checked') === 'true';
  const describe = el => {
    const parts = [];
    for (let e = el, i = 0; e && i < 4; e = e.parentElement, i++)
      parts.push(e.tagName.toLowerCase() + (e.id ? '#' + e.id : '') + (e.classList.length ? '.' + [...e.classList].slice(0, 2).join('.') : ''));
    return parts.join(' < ');
  };
  const dataOf = el => {
    for (let e = el, i = 0; e && i < 4; e = e.parentElement, i++) {
      const d = e.data || (e.__data && e.__data.data);
      if (d) { try { return JSON.stringify(d).slice(0, 4000); } catch (x) { } }
    }
    return '';
  };
  const act = (el, how) => {
    if (isOn(el)) { el.click(); return 'turned-off|' + how + '|' + describe(el); }
    return 'off|' + how + '|' + describe(el);
  };
  // 0. Where it is now (December 2026): the switch with id ""automix"".
  const known = document.querySelector('tp-yt-paper-toggle-button#automix');
  if (known) return act(known, 'id');
  const all = [...document.querySelectorAll(SWITCHES)];
  // 1. The page's own data.
  for (const el of all) if (/automix|autoplay/i.test(dataOf(el)) || /automix|autoplay/i.test(el.id + ' ' + el.className)) return act(el, 'data');
  // 2. The only switch in the Up next queue.
  const item = document.querySelector('ytmusic-player-queue-item');
  for (let box = item && item.parentElement; box && box !== document.body; box = box.parentElement) {
    const inside = all.filter(el => box.contains(el));
    if (inside.length === 1) return act(inside[0], 'queue');
    if (inside.length > 1) break;
  }
  // 3. Its label.
  const words = ['autoplay', 'reproducción automática', 'reprodução automática', 'lecture automatique', 'automatische wiedergabe',
    'riproduzione automatica', 'autoodtwarzanie', 'автовоспроизведение', 'otomatik oynatma', '自動再生', '자동재생', '自动播放', '自動播放'];
  for (const el of all) {
    let t = (el.getAttribute('aria-label') || '') + ' ' + (el.textContent || '');
    for (let p = el.parentElement, i = 0; p && i < 3; p = p.parentElement, i++) { const x = p.textContent || ''; if (x.length < 160) t += ' ' + x; }
    if (words.some(w => t.toLowerCase().includes(w))) return act(el, 'label');
  }
  return 'missing';
})()";

        /// <summary>
        /// Puts YouTube Music's own Repeat in "all" mode (the button cycles off / all / one), so the playlist goes round
        /// by itself like the game's categories: after the last song, or "next" on it, the first one plays, without
        /// opening the playlist again. One click per call (the page updates its mode a moment later). Returns 'all',
        /// 'clicked|mode', 'nobutton|mode' or 'unknown'.
        /// </summary>
        internal const string RepeatAllJs = @"(() => {
  const bar = document.querySelector('ytmusic-player-bar');
  if (!bar) return 'unknown';
  const mode = () => {
    const a = bar.getAttribute('repeat-mode') || bar.getAttribute('repeat-mode_');
    if (a) return a.toUpperCase();
    const d = bar.__data || {};
    const m = d.repeatMode || bar.repeatMode || (bar.playerApi && bar.playerApi.getRepeatMode && bar.playerApi.getRepeatMode());
    return m ? String(m).toUpperCase() : '';
  };
  const m = mode();
  if (!m) return 'unknown';
  if (m === 'ALL') return 'all';
  const button = bar.querySelector('.repeat');
  if (!button) return 'nobutton|' + m;
  button.click();
  return 'clicked|' + m;
})()";

        /// <summary>Diagnostics: the page's play queue (songs, the selected one) and its repeat mode, as one line.</summary>
        internal const string QueueInfoJs = @"(() => {
  const bar = document.querySelector('ytmusic-player-bar');
  const items = [...document.querySelectorAll('ytmusic-player-queue #contents > ytmusic-player-queue-item, ytmusic-player-queue-item')];
  const sel = items.findIndex(e => e.hasAttribute('selected'));
  const rep = bar ? (bar.getAttribute('repeat-mode') || bar.getAttribute('repeat-mode_') || ((bar.__data || {}).repeatMode) || '?') : 'no bar';
  return 'queue ' + items.length + ' song(s), selected ' + (sel + 1) + ', repeat ' + rep;
})()";

        /// <summary>Self-check: the page controls the mod relies on.</summary>
        internal const string DiagJs = @"(() => {
  const missing = [], optional = [];
  const p = document.querySelector('#movie_player');
  ['playVideo', 'pauseVideo', 'getPlayerState', 'getVideoData', 'getVolume'].forEach(f => { if (!p || typeof p[f] !== 'function') missing.push('player.' + f); });
  if (!document.querySelector('.next-button.ytmusic-player-bar')) missing.push('next button');
  if (!document.querySelector('.previous-button.ytmusic-player-bar')) missing.push('previous button');
  const bar = document.querySelector('ytmusic-player-bar');
  if (!bar || typeof bar.updateVolume !== 'function') missing.push('volume control');
  if (!bar || !bar.queue || typeof bar.queue.shuffle !== 'function') missing.push('shuffle');
  const app = document.querySelector('ytmusic-app');
  if (!app || !app.networkManager || typeof app.networkManager.fetch !== 'function') optional.push('song list paging');
  // Each has its own way round if missing: only noted in the log, so a report says at once what YouTube Music changed.
  const notes = [];
  if (!document.querySelector('ytmusic-player-queue-item')) notes.push('queue items (ytmusic-player-queue-item)');
  if (!bar || !(bar.getAttribute('repeat-mode') || bar.getAttribute('repeat-mode_') || (bar.__data && bar.__data.repeatMode))) notes.push('repeat mode (ytmusic-player-bar repeat-mode)');
  if (!document.querySelector('tp-yt-paper-toggle-button#automix, #automix')) notes.push('autoplay switch (#automix)');
  let version = '';
  try { version = (window.ytcfg && ytcfg.get && ytcfg.get('INNERTUBE_CLIENT_VERSION')) || ''; } catch (e) { }
  return JSON.stringify({ missing, optional, notes, version });
})()";

        /// <summary>
        /// Audio capture (technique from Pear Desktop): the video element goes through an AudioWorklet that posts 16-bit
        /// stereo PCM to the host and outputs silence, so nothing plays on the speakers outside the game. Each chunk
        /// starts with a 4-byte header: a counter that changes whenever the video loads or seeks, so the mod can tell
        /// the old song's audio (still on its way) from the new one's.
        /// </summary>
        internal const string CaptureJs = @"(() => {
  if (window.top !== window || !location.host.endsWith('music.youtube.com')) return;
  // Runs on the audio thread, so a busy page cannot make it miss audio: it collects 1024-frame chunks (~21 ms) of
  // 16-bit stereo and hands them to the page, which forwards them to the host (late at worst, never lost).
  const WORKLET = `
    class DymCapture extends AudioWorkletProcessor {
      constructor() {
        super();
        this.n = 0;
        this.seq = 0;
        this.pcm = this.chunk();
        this.out = null; // the worker's port once it is there (see WORKER), else the page
        this.port.onmessage = e => { if (e.data && e.data.out) this.out = e.data.out; else this.seq = e.data; };
      }
      chunk() { const c = new Int16Array(2 + 2048); c[0] = this.seq; return c; }
      process(inputs) {
        // Without input (between songs, while a source changes) it still sends silence, so the stream never
        // stops: a pause in the music then lasts exactly as long as on YouTube Music, with nothing added.
        const input = inputs[0];
        const has = input && input.length > 0;
        const L = has ? input[0] : null, R = has ? (input.length > 1 ? input[1] : input[0]) : null;
        const frames = has ? L.length : 128;
        for (let i = 0; i < frames; i++) {
          this.pcm[2 + 2 * this.n] = has ? Math.max(-1, Math.min(1, L[i])) * 32767 : 0;
          this.pcm[3 + 2 * this.n] = has ? Math.max(-1, Math.min(1, R[i])) * 32767 : 0;
          if (++this.n === 1024) {
            (this.out || this.port).postMessage(this.pcm.buffer, [this.pcm.buffer]);
            this.pcm = this.chunk();
            this.n = 0;
          }
        }
        return true;
      }
    }
    registerProcessor('dym-capture', DymCapture);`;
  // The direct route: a worker takes the chunks straight from the audio thread and sends them to the player
  // program over a local WebSocket (127.0.0.1, set up by the program in window.__dymAudioSocket). The page's main
  // thread, which YouTube Music keeps busy at times (e.g. shuffling a long queue), is not on the way. While the
  // socket is not open, the worker hands the chunks to the page, which sends them the usual way.
  const WORKER = `
    let ws = null, open = false, url = null;
    const connect = () => {
      try {
        ws = new WebSocket(url);
        ws.binaryType = 'arraybuffer';
        ws.onopen = () => { open = true; postMessage({ state: 'socket' }); };
        ws.onclose = () => { const was = open; open = false; ws = null; if (was) postMessage({ state: 'page' }); setTimeout(connect, 2000); };
      } catch (e) { postMessage({ state: 'page (' + e + ')' }); }
    };
    onmessage = e => {
      const d = e.data;
      if (d && d.url) { url = d.url; connect(); }
      if (d && d.port) d.port.onmessage = m => { if (open) ws.send(m.data); else postMessage(m.data, [m.data]); };
    };`;
  const send = buffer => {
    const bytes = new Uint8Array(buffer);
    let bin = '';
    for (let i = 0; i < bytes.length; i += 0x8000) bin += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
    chrome.webview.postMessage('A' + btoa(bin));
  };
  const install = () => {
    if (window.__dymCap) return true;
    const v = document.querySelector('video');
    if (!v || !window.chrome || !chrome.webview) return false;
    // No output device: the page renders its audio for the capture only, timed by the renderer, not by a muted
    // (and on some versions slow) output stream; nothing of it reaches Windows' mixer. Else the default device.
    let ctx;
    try { ctx = new AudioContext({ sampleRate: 48000, sinkId: { type: 'none' } }); }
    catch (e) { ctx = new AudioContext({ sampleRate: 48000 }); }
    const src = ctx.createMediaElementSource(v);
    const silent = ctx.createGain();
    silent.gain.value = 0;
    silent.connect(ctx.destination);
    const cap = window.__dymCap = { ctx, src, mode: 'starting', seq: 0 };
    // A new song (or a jump within one): change the counter carried by every chunk.
    const bump = () => {
      cap.seq = (cap.seq + 1) & 0x7fff;
      if (cap.node) cap.node.port.postMessage(cap.seq);
    };
    v.addEventListener('loadstart', bump);
    v.addEventListener('seeking', bump);
    // Until the capture is connected (a moment on a new page), the song would play unheard: hold it, then play it
    // from the start (if it had only just begun).
    cap.ready = false;
    cap.held = false;
    const hold = () => { if (!cap.ready) { cap.held = true; v.pause(); } };
    if (!v.paused) hold();
    v.addEventListener('play', hold);
    const connected = () => {
      cap.ready = true;
      v.removeEventListener('play', hold);
      if (cap.held) {
        cap.held = false;
        if (v.currentTime < 5) v.currentTime = 0;
        if (!window.__dymKeepPaused) { const p = v.play(); if (p && p.catch) p.catch(() => {}); } // held at the start on purpose: stays
      }
    };
    setTimeout(() => { if (!cap.ready) connected(); }, 3000); // never hold it for long, whatever happens
    // Fallback (older approach): runs on the page's main thread, so a busy page can drop bits of audio.
    const useScriptProcessor = () => {
      const proc = ctx.createScriptProcessor(2048, 2, 2);
      proc.onaudioprocess = e => {
        const b = e.inputBuffer, L = b.getChannelData(0), R = b.getChannelData(b.numberOfChannels > 1 ? 1 : 0);
        const n = L.length, pcm = new Int16Array(2 + n * 2);
        pcm[0] = cap.seq;
        for (let i = 0; i < n; i++) {
          pcm[2 + 2 * i] = Math.max(-1, Math.min(1, L[i])) * 32767;
          pcm[3 + 2 * i] = Math.max(-1, Math.min(1, R[i])) * 32767;
        }
        send(pcm.buffer);
      };
      src.connect(proc);
      proc.connect(silent);
      cap.proc = proc;
      cap.mode = 'scriptprocessor';
      connected();
    };
    try {
      const url = URL.createObjectURL(new Blob([WORKLET], { type: 'text/javascript' }));
      ctx.audioWorklet.addModule(url).then(() => {
        const node = new AudioWorkletNode(ctx, 'dym-capture', { numberOfInputs: 1, numberOfOutputs: 1, outputChannelCount: [2] });
        node.port.onmessage = e => send(e.data);
        node.port.postMessage(cap.seq);
        if (window.__dymAudioSocket && window.Worker) {
          try {
            const worker = new Worker(URL.createObjectURL(new Blob([WORKER], { type: 'text/javascript' })));
            const channel = new MessageChannel();
            worker.onmessage = e => { if (e.data && e.data.state) cap.route = e.data.state; else send(e.data); };
            worker.postMessage({ url: window.__dymAudioSocket, port: channel.port2 }, [channel.port2]);
            node.port.postMessage({ out: channel.port1 }, [channel.port1]);
            cap.worker = worker;
            cap.route = 'page (connecting)';
          } catch (e) { cap.route = 'page (' + e + ')'; }
        }
        src.connect(node);
        node.connect(silent);
        cap.node = node;
        cap.mode = 'worklet';
        connected();
      }).catch(e => { cap.error = String(e); useScriptProcessor(); });
    } catch (e) {
      cap.error = String(e);
      useScriptProcessor();
    }
    const resume = () => { if (ctx.state !== 'running') ctx.resume(); };
    v.addEventListener('play', resume);
    resume();
    return true;
  };
  if (!install()) {
    const t = setInterval(() => { if (install()) clearInterval(t); }, 100);
  }
})();";

        /// <summary>Which audio capture is running (worklet / scriptprocessor), and why the worklet failed if it did.</summary>
        internal const string CaptureModeJs = @"(window.__dymCap ? window.__dymCap.mode + (window.__dymCap.error ? ' (' + window.__dymCap.error + ')' : '')
  + ', via ' + (window.__dymCap.route || 'page')
  + ', output ' + (window.__dymCap.ctx.sinkId && window.__dymCap.ctx.sinkId.type === 'none' ? 'none' : 'device') : 'none')";

        /// <summary>Shared helpers (window.__dym) that read songs out of YouTube Music's list data.</summary>
        internal const string TrackHelpersJs = @"
  window.__dym = window.__dym || {
    runs: c => ((c && c.text && c.text.runs) || []),
    pageType: r => { try { return r.navigationEndpoint.browseEndpoint.browseEndpointContextSupportedConfigs.browseEndpointContextMusicConfig.pageType; } catch (e) { return ''; } },
    headerArtist: () => { const a = document.querySelector('ytmusic-responsive-header-renderer .strapline-text a, ytmusic-responsive-header-renderer .strapline-text, ytmusic-detail-header-renderer .subtitle a'); return a ? a.textContent.replace(/\s+/g, ' ').trim() : ''; },
    parse: function (d) {
      const flex = (d.flexColumns || []).map(c => this.runs(c.musicResponsiveListItemFlexColumnRenderer));
      const title = (flex[0] || []).map(r => r.text).join('');
      const people = [].concat(...flex.slice(1)).filter(r => { const t = this.pageType(r); return t === 'MUSIC_PAGE_TYPE_ARTIST' || t === 'MUSIC_PAGE_TYPE_USER_CHANNEL'; });
      const fixed = (d.fixedColumns || []).map(c => { const r = c.musicResponsiveListItemFixedColumnRenderer || {}; return (r.text && (r.text.simpleText || (r.text.runs || []).map(x => x.text).join(''))) || ''; });
      // A live stream never ends: it has no length (or a ""LIVE"" mark instead of one); taken as not playable.
      const duration = fixed[0] || '';
      const live = !/^\d+(:\d\d){1,2}$/.test(duration.trim()) || /LIVE/.test(JSON.stringify(d.badges || []));
      return { title, artist: people.length ? people.map(r => r.text).join(', ') : this.headerArtist(),
        duration, videoId: (d.playlistItemData && d.playlistItemData.videoId) || '', live,
        playable: d.musicItemRendererDisplayPolicy !== 'MUSIC_ITEM_RENDERER_DISPLAY_POLICY_GREY_OUT' && !live };
    },
    collect: function (root) {
      const items = []; let token = null;
      const walk = o => {
        if (!o || typeof o !== 'object') return;
        if (Array.isArray(o)) { o.forEach(walk); return; }
        for (const k in o) {
          const v = o[k];
          if (k === 'musicResponsiveListItemRenderer') { items.push(this.parse(v)); continue; }
          if (k === 'continuationCommand' && v && v.token) token = v.token;
          else if (k === 'nextContinuationData' && v && v.continuation) token = v.continuation;
          walk(v);
        }
      };
      walk(root);
      return { items, token };
    }
  };";

        /// <summary>Who a playlist/album is credited to: the header's data (album artists or playlist owner), then visible text as a fallback.</summary>
        internal const string OwnerJs = @"(() => {
  const clean = t => (t || '').replace(/\s+/g, ' ').trim();
  const txt = r => r ? (r.simpleText || r.content || (r.runs || []).map(x => x.text).join('')) : '';
  const hosts = [...document.querySelectorAll('ytmusic-responsive-header-renderer, ytmusic-detail-header-renderer, ytmusic-editable-playlist-detail-header-renderer')];
  for (const el of hosts) {
    const d = el.data || (el.__data && el.__data.data) || {};
    let found = '';
    const walk = (o, depth) => {
      if (found || !o || typeof o !== 'object' || depth > 10) return;
      if (o.straplineTextOne) { found = clean(txt(o.straplineTextOne)); if (found) return; }
      if (o.avatarStackViewModel && o.avatarStackViewModel.text) { found = clean(txt(o.avatarStackViewModel.text)); if (found) return; }
      for (const k in o) walk(o[k], depth + 1);
    };
    walk(d, 0);
    if (found) return found;
  }
  for (const sel of ['ytmusic-responsive-header-renderer .strapline-text', 'ytmusic-responsive-header-renderer .strapline', 'ytmusic-responsive-header-renderer .facepile-names', 'ytmusic-responsive-header-renderer yt-avatar-stack-view-model', 'ytmusic-detail-header-renderer .subtitle a']) {
    const e = document.querySelector(sel);
    if (e && clean(e.textContent)) return clean(e.textContent);
  }
  return '';
})()";

        /// <summary>Outline of the page header, logged when the owner could not be found.</summary>
        internal const string OwnerDebugJs = @"[...document.querySelectorAll('ytmusic-responsive-header-renderer *[class]')].slice(0, 60).map(e => e.tagName.toLowerCase() + '.' + String(e.className).split(' ')[0] + (e.children.length ? '' : '=' + e.textContent.trim().slice(0, 30))).join(' | ')";

        /// <summary>First page of the song list, plus the playlist's name and owner.</summary>
        internal const string FirstPageJs = "(async () => {" + TrackHelpersJs + @"
  const sleep = ms => new Promise(r => setTimeout(r, ms));
  const findShelf = () => document.querySelector('ytmusic-playlist-shelf-renderer')
    || document.querySelector('ytmusic-two-column-browse-results-renderer #secondary ytmusic-shelf-renderer')
    || document.querySelector('ytmusic-section-list-renderer ytmusic-shelf-renderer');
  let shelf = null;
  for (let i = 0; i < 40 && !(shelf = findShelf()); i++) await sleep(500);
  if (!shelf) return JSON.stringify({ error: 'no-shelf', url: location.href });
  for (let i = 0; i < 20 && !shelf.querySelector('ytmusic-responsive-list-item-renderer'); i++) await sleep(250);
  let r = __dym.collect(shelf.data || shelf.__data && shelf.__data.data);
  if (!r.items.length) r = __dym.collect([...shelf.querySelectorAll('ytmusic-responsive-list-item-renderer')].map(e => ({ musicResponsiveListItemRenderer: e.data || {} })));
  const h = document.querySelector('ytmusic-responsive-header-renderer h1, ytmusic-detail-header-renderer .title, ytmusic-editable-playlist-detail-header-renderer h1');
  return JSON.stringify({ name: h ? h.textContent.replace(/\s+/g, ' ').trim() : '', owner: " + OwnerJs + ", ownerDebug: " + OwnerDebugJs + @", items: r.items, token: r.token });
})()";

        /// <summary>Next page of the song list. Replace <c>__TOKEN__</c> with the continuation token (JSON string).</summary>
        internal const string MorePageJs = "(async () => {" + TrackHelpersJs + @"
  const tok = __TOKEN__;
  const app = document.querySelector('ytmusic-app');
  if (!app || !app.networkManager) return JSON.stringify({ error: 'no-network-manager' });
  let r = { items: [], token: null }, err = '';
  try { r = __dym.collect(await app.networkManager.fetch('/browse', { continuation: tok })); } catch (e) { err = String(e); }
  if (!r.items.length) {
    try { r = __dym.collect(await app.networkManager.fetch('/browse?ctoken=' + encodeURIComponent(tok) + '&continuation=' + encodeURIComponent(tok) + '&type=next', {})); } catch (e) { err += ' / ' + e; }
  }
  return JSON.stringify({ items: r.items, token: r.token, error: r.items.length ? undefined : (err || 'no-items') });
})()";

        /// <summary>
        /// Asks Google, now, whether this page's session is still valid: the same request YouTube Music makes for the
        /// account menu (the avatar at the top right). Only which kind of menu came back is looked at (the signed-in
        /// one or the "sign in" one); nothing of the account is kept.
        /// </summary>
        internal const string AccountCheckJs = @"(async () => {
  const app = document.querySelector('ytmusic-app');
  if (!app || !app.networkManager || typeof app.networkManager.fetch !== 'function') return JSON.stringify({ error: 'no-network-manager' });
  try {
    const answer = JSON.stringify(await app.networkManager.fetch('/account/account_menu', {}) || {});
    if (answer.indexOf('activeAccountHeaderRenderer') >= 0) return JSON.stringify({ signedIn: true });
    if (/signInEndpoint|""signIn/.test(answer)) return JSON.stringify({ signedIn: false });
    return JSON.stringify({ error: 'unknown answer (' + answer.length + ' chars)' });
  } catch (e) {
    const m = String(e);
    if (/\b(401|403)\b|unauthori/i.test(m)) return JSON.stringify({ signedIn: false });
    return JSON.stringify({ error: m.slice(0, 200) });
  }
})()";

        /// <summary>Existence check of a playlist/album page: name and owner, or the reason it is not available.</summary>
        internal const string ProbeJs = @"(async () => {
  const sleep = ms => new Promise(r => setTimeout(r, ms));
  const sel = 'ytmusic-responsive-header-renderer h1, ytmusic-detail-header-renderer .title, ytmusic-editable-playlist-detail-header-renderer h1';
  let loggedIn = null; try { loggedIn = !!ytcfg.get('LOGGED_IN'); } catch (e) {}
  for (let i = 0; i < 48; i++) {
    const h = document.querySelector(sel);
    if (h && h.textContent.trim()) return JSON.stringify({ ok: true, loggedIn, name: h.textContent.replace(/\s+/g, ' ').trim(), owner: " + OwnerJs + ", ownerDebug: " + OwnerDebugJs + @" });
    const m = document.querySelector('ytmusic-message-renderer');
    if (m && m.offsetParent !== null && m.textContent.trim()) return JSON.stringify({ ok: false, loggedIn, error: m.textContent.replace(/\s+/g, ' ').trim() });
    if (!/^\/(playlist|browse)/.test(location.pathname)) return JSON.stringify({ ok: false, loggedIn, error: 'redirected' });
    await sleep(250);
  }
  return JSON.stringify({ ok: false, loggedIn, error: 'timeout' });
})()";
    }
}
