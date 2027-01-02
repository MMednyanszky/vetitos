namespace HymnProjector.Services;

/// <summary>Az OBS böngészőforrásban megjelenő oldal (HTML, CSS és JavaScript egyben).</summary>
public static class ObsPage
{
    public const string Html = """
<!DOCTYPE html>
<html lang="hu">
<head>
<meta charset="utf-8">
<title>Énekvetítő – OBS</title>
<style>
  html, body { margin: 0; height: 100%; overflow: hidden; background: transparent; }
  #bg, #dim, #blackout { position: fixed; left: 0; top: 0; right: 0; bottom: 0; display: none; }
  #bg { background-size: cover; background-position: center; background-repeat: no-repeat; }
  #blackout { background: #000; opacity: 0; }
  #media { position: fixed; left: 0; top: 0; right: 0; bottom: 0; opacity: 0; transition: opacity .25s; pointer-events: none; }
  #media img, #media video { position: absolute; left: 0; top: 0; width: 100%; height: 100%; object-fit: contain; display: none; }
  #stage { position: fixed; left: 0; top: 0; right: 0; bottom: 0; }
  .blk, #probe {
    position: absolute; margin: 0; padding: 0; box-sizing: border-box; text-align: center;
    white-space: pre-line; overflow-wrap: normal; word-break: normal; line-height: normal;
  }
  .blk { opacity: 0; }
  #probe { visibility: hidden; left: -99999px; top: 0; }
</style>
</head>
<body>
<div id="bg"></div>
<div id="dim"></div>
<div id="media"><img id="img" alt=""><video id="vid" playsinline></video></div>
<div id="stage"></div>
<div id="blackout"></div>
<div id="probe"></div>
<script>
(function () {
  'use strict';

  var params = new URLSearchParams(location.search);
  var withBg = params.get('bg') === '1';

  var stage = document.getElementById('stage');
  var probe = document.getElementById('probe');
  var bg = document.getElementById('bg');
  var dim = document.getElementById('dim');
  var blackout = document.getElementById('blackout');
  var mediaLayer = document.getElementById('media');
  var img = document.getElementById('img');
  var vid = document.getElementById('vid');
  var lastRestart = 0;

  function makeBlock() {
    var e = document.createElement('div');
    e.className = 'blk';
    stage.appendChild(e);
    return e;
  }

  // els[0]: elsődleges szöveg, els[1]: másodlagos. Páros váltásnál a két elem szerepet cserélhet.
  var els = [makeBlock(), makeBlock()];
  var state = null;
  var timers = [];

  function clearTimers() { timers.forEach(clearTimeout); timers = []; }
  function later(fn, ms) { timers.push(setTimeout(fn, ms)); }
  function fontStack(name) { return '"' + String(name || 'Segoe UI').replace(/"/g, '') + '", "Segoe UI", sans-serif'; }

  function measure(text, px, width) {
    probe.style.width = width + 'px';
    probe.style.fontSize = px + 'px';
    probe.textContent = text;
    return { h: probe.offsetHeight, over: probe.scrollWidth > probe.clientWidth + 1 };
  }

  // Ugyanaz az illesztés, mint a vetítőablakban: a lehető legnagyobb betűméret, amelynél minden kifér.
  function computeLayout(s) {
    var vw = window.innerWidth, vh = window.innerHeight;
    var pad = Math.max(6, Math.min(vw, vh) * 0.04);
    var availW = vw - 2 * pad, availH = vh - 2 * pad;

    var blocks = [];
    if (s.text) blocks.push({ slot: 0, text: s.text, scale: 1 });
    if (s.text2) blocks.push({ slot: 1, text: s.text2, scale: s.scale2 });
    if (!blocks.length || availW < 10 || availH < 10) return null;

    probe.style.fontFamily = fontStack(s.font);
    var maxPx = Math.max(8, (s.maxFontFrac || 0.2) * vh);

    function fits(size) {
      var total = blocks.length > 1 ? size * 0.6 : 0;
      for (var i = 0; i < blocks.length; i++) {
        var m = measure(blocks[i].text, size * blocks[i].scale, availW);
        if (m.over) return false;
        total += m.h;
      }
      return total <= availH;
    }

    var lo = 8, hi = maxPx, size;
    if (fits(hi)) size = hi;
    else if (!fits(lo)) size = lo;
    else {
      while (hi - lo > 0.5) {
        var mid = (lo + hi) / 2;
        if (fits(mid)) lo = mid; else hi = mid;
      }
      size = lo;
    }

    var heights = blocks.map(function (b) { return measure(b.text, size * b.scale, availW).h; });
    var gap = blocks.length > 1 ? size * 0.6 : 0;
    var total = heights.reduce(function (a, b) { return a + b; }, 0) + gap * (blocks.length - 1);
    var y = pad + Math.max(0, (availH - total) / 2);

    var out = [null, null];
    blocks.forEach(function (b, i) {
      var ox = b.slot === 0 ? s.offsetX : s.offset2X;
      var oy = b.slot === 0 ? s.offsetY : s.offset2Y;
      out[b.slot] = { size: size * b.scale, left: pad + ox * vw, top: y + oy * vh, width: availW };
      y += heights[i] + gap;
    });
    return out;
  }

  function playVideo() {
    if (!vid.paused) return;
    var p = vid.play();
    if (p && p.catch) {
      // Hang nélküli automatikus lejátszás tartalék (az OBS böngészője engedi a hangosat is).
      p.catch(function () { vid.muted = true; var q = vid.play(); if (q && q.catch) q.catch(function () {}); });
    }
  }

  // Kép és videó megjelenítése. A videó a kezelő szándéka (lejátszás/szünet/elölről) és az elsötétítés szerint fut.
  function renderMedia(s) {
    var isImage = s.kind === 'image' && !!s.mediaUrl;
    var isVideo = s.kind === 'video' && !!s.mediaUrl;

    // Az átlátszó változatban az elsötétítés elrejti a médiát is; a ?bg=1 változatban a fekete réteg takarja.
    mediaLayer.style.opacity = (isImage || isVideo) && (withBg || !s.blackout) ? 1 : 0;

    if (isImage) {
      if (img.dataset.src !== s.mediaUrl) { img.dataset.src = s.mediaUrl; img.src = s.mediaUrl; }
      img.style.display = 'block';
    } else {
      img.style.display = 'none';
      if (img.dataset.src) { img.removeAttribute('src'); img.dataset.src = ''; }
    }

    if (isVideo) {
      if (vid.dataset.src !== s.mediaUrl) {
        vid.dataset.src = s.mediaUrl;
        lastRestart = s.videoRestart;
        vid.src = s.mediaUrl;
        vid.load();
      } else if (s.videoRestart !== lastRestart) {
        lastRestart = s.videoRestart;
        try { vid.currentTime = 0; } catch (e) { /* még nincs betöltve */ }
      }
      vid.volume = Math.min(1, Math.max(0, s.volume == null ? 1 : s.volume));
      vid.muted = !!s.muted;
      vid.style.display = 'block';
      if (s.videoPlaying && !s.blackout) playVideo(); else vid.pause();
    } else {
      vid.pause();
      vid.style.display = 'none';
      if (vid.dataset.src) { vid.removeAttribute('src'); vid.load(); vid.dataset.src = ''; }   // a fájl felszabadul
    }
  }

  function render(s, animate) {
    var prev = state;
    state = s;
    clearTimers();

    // Háttér (csak a ?bg=1 változatban) és elsötétítés
    if (withBg) {
      document.body.style.background = s.bgColor;
      var hasImage = !!s.hasBgImage;
      bg.style.display = hasImage ? 'block' : 'none';
      if (hasImage) bg.style.backgroundImage = 'url("/background?v=' + s.bgVersion + '")';
      dim.style.display = hasImage ? 'block' : 'none';
      dim.style.background = 'rgba(0,0,0,' + s.bgDim + ')';
      blackout.style.display = 'block';
      blackout.style.transition = 'opacity .25s';
      blackout.style.opacity = s.blackout ? 1 : 0;
      stage.style.opacity = 1;
    } else {
      stage.style.transition = 'opacity .25s';
      stage.style.opacity = s.blackout ? 0 : 1;
    }

    renderMedia(s);

    var texts = s.kind === 'verse' ? [s.text || '', s.text2 || ''] : ['', ''];
    var view = { text: texts[0], text2: texts[1], font: s.font, maxFontFrac: s.maxFontFrac, scale2: s.scale2,
                 offsetX: s.offsetX, offsetY: s.offsetY, offset2X: s.offset2X, offset2Y: s.offset2Y };

    // Morph: csak páros szövegnél, ha a régi vagy az új állapotban van másodlagos szöveg.
    var dur = animate && s.morphMs > 0 && prev && (prev.text2 || view.text2) ? s.morphMs : 0;
    var fullTransition = dur > 0
      ? 'left ' + dur + 'ms ease, top ' + dur + 'ms ease, font-size ' + dur + 'ms ease, color ' + dur + 'ms ease, opacity ' + dur + 'ms ease'
      : 'none';

    // Szerepcsere: az azonos szövegű blokk a másik helyre mozog (pl. a „következő” versszak „aktuálissá” lép elő).
    if (dur > 0) {
      var t0 = els[0].dataset.text || '', t1 = els[1].dataset.text || '';
      if ((view.text && t1 === view.text && t0 !== view.text) || (view.text2 && t0 === view.text2 && t1 !== view.text2)) {
        els.reverse();
      }
    }

    var layout = computeLayout(view);

    [0, 1].forEach(function (i) {
      var el = els[i];
      var want = texts[i];
      var shown = el.dataset.text || '';
      var lay = layout ? layout[i] : null;
      var color = i === 0 ? s.color : s.color2;

      el.style.fontFamily = fontStack(s.font);
      el.style.transition = fullTransition;

      function place() {
        if (!lay) return;
        el.style.width = lay.width + 'px';
        el.style.left = lay.left + 'px';
        el.style.top = lay.top + 'px';
        el.style.fontSize = lay.size + 'px';
        el.style.color = color;
      }

      if (want === '') {
        // Elmaradó szöveg: elhalványul, a tartalma az elhalványulásig megmarad.
        el.style.opacity = 0;
        if (shown) {
          el.dataset.text = '';
          if (dur > 0) later(function () { if (!el.dataset.text) el.textContent = ''; }, dur);
          else el.textContent = '';
        }
      } else if (want === shown) {
        place();
        el.style.opacity = 1;
      } else if (shown === '') {
        // Új szöveg: a helyére kerül, majd előtűnik.
        el.style.transition = 'none';
        el.textContent = want;
        el.dataset.text = want;
        place();
        void el.offsetWidth;
        el.style.transition = dur > 0 ? 'opacity ' + dur + 'ms ease' : 'none';
        el.style.opacity = 1;
        if (dur > 0) later(function () { el.style.transition = fullTransition; }, dur + 30);
      } else {
        // Szövegcsere: átúszás (előbb elhalványul, majd az új szöveg előtűnik).
        place();
        if (dur > 0) {
          el.style.opacity = 0;
          later(function () {
            el.textContent = want;
            el.dataset.text = want;
            el.style.opacity = 1;
          }, dur / 2);
        } else {
          el.textContent = want;
          el.dataset.text = want;
          el.style.opacity = 1;
        }
      }
    });
  }

  window.addEventListener('resize', function () { if (state) render(state, false); });

  function connect() {
    var source = new EventSource('/events');
    source.onmessage = function (ev) {
      try { render(JSON.parse(ev.data), true); } catch (err) { console.error(err); }
    };
    // Kapcsolatvesztésnél a böngésző magától újracsatlakozik.
  }

  window.__render = render;   // hibakereséshez
  connect();
})();
</script>
</body>
</html>
""";
}
