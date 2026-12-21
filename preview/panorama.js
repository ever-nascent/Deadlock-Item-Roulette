// A small stand-in for Deadlock's window system (Panorama), just enough for Deadworks' client script to build and style a
// panel with it. It keeps the rules that differ from the web and that a page can get wrong:
//   - children are cut off at their parent's edge unless overflow is noclip
//   - children of a panel without flow all start in the same corner, moved by *-align and margins
//   - a style it does not know is reported, not ignored
// It is a check, not proof: fonts, line heights and image scaling are only close to the game's.
'use strict';
const Panorama = (() => {
  const LATENCY = +(new URLSearchParams(location.search).get('ping') ?? 60);
  const hudEl = document.getElementById('hud');
  const problems = [];
  const report = t => { if (!problems.includes(t)) { problems.push(t); console.warn('[panorama]', t); } };
  let icons = {};

  // The game's texture paths, mapped onto the copies in deadlock-assets.
  function url(path) {
    const p = path.replace(/^url\(\s*"?/, '').replace(/"?\s*\)$/, '');
    if (icons[p]) return 'icons/' + icons[p] + '.png';
    let m;
    if ((m = p.match(/^s2r:\/\/panorama\/images\/(.+)_(psd|png)\.vtex$/))) return `ui/images/${m[1]}.png`;
    if ((m = p.match(/^s2r:\/\/panorama\/images\/(.+)\.vsvg$/))) return `ui/icons/${m[1]}.svg`;
    if ((m = p.match(/^file:\/\/\{images\}\/hud\/abilities\//))) return 'data:image/svg+xml,' + encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><circle cx="5" cy="5" r="4" fill="#d4b8f0"/></svg>');
    report('unknown image ' + p);
    return '';
  }

  const same = new Set(['width', 'height', 'maxWidth', 'minWidth', 'maxHeight', 'minHeight', 'marginLeft', 'marginRight', 'marginTop', 'marginBottom', 'margin', 'padding', 'opacity', 'color', 'backgroundColor', 'border', 'borderTop',
    'borderBottom', 'borderColor', 'borderRadius', 'transform', 'zIndex', 'fontFamily', 'fontSize', 'fontWeight', 'letterSpacing', 'textAlign', 'lineHeight', 'textShadow', 'boxShadow', 'backgroundSize', 'backgroundRepeat',
    'backgroundPosition', 'transitionDuration', 'transitionTimingFunction', 'pointerEvents']);
  const align = { left: 'start', top: 'start', center: 'center', middle: 'center', right: 'end', bottom: 'end' };

  class Panel {
    constructor(type, parent, id) {
      this.paneltype = type; this.id = id || ''; this.kids = []; this.parent = parent; this.valid = true; this.events = {}; this.raw = {};
      this.el = document.createElement(type === 'Label' ? 'span' : 'div');
      if (this.id) this.el.dataset.id = this.id;
      const s = this.el.style;
      s.boxSizing = 'border-box'; s.position = 'relative'; s.flex = 'none';
      if (type === 'Label') { s.whiteSpace = 'pre-wrap'; s.lineHeight = '1.2'; } else { s.overflow = 'hidden'; this.flow('none'); }
      if (type === 'Image') { s.backgroundSize = 'contain'; s.backgroundPosition = 'center'; s.backgroundRepeat = 'no-repeat'; }
      this.style = new Proxy({}, { set: (_, k, v) => { this.set(k, String(v)); return true; }, get: (_, k) => this.raw[k] });
      if (parent) { parent.kids.push(this); parent.el.append(this.el); this.place(); }
    }
    flow(dir) {
      const s = this.el.style;
      this.dir = dir;
      if (dir === 'none') { s.display = 'grid'; s.gridTemplate = 'minmax(0,1fr) / minmax(0,1fr)'; }
      else { s.display = 'flex'; s.flexDirection = dir === 'down' ? 'column' : 'row'; }
      this.kids.forEach(k => k.place());
    }
    place() {
      const s = this.el.style, h = align[this.raw.horizontalAlign] ?? 'start', v = align[this.raw.verticalAlign] ?? 'start';
      if (this.parent.dir === 'none') { s.gridArea = '1 / 1'; s.justifySelf = h; s.alignSelf = v; }
      else { s.gridArea = ''; s.alignSelf = this.parent.dir === 'down' ? h : v; }
    }
    set(k, v) {
      const s = this.el.style;
      this.raw[k] = v;
      if (k === 'flowChildren') return this.flow(v);
      if (k === 'horizontalAlign' || k === 'verticalAlign') return this.parent && this.place();
      if (k === 'overflow') return void (s.overflow = v === 'noclip' ? 'visible' : 'hidden');
      if (k === 'visibility') return void (this.hidden(v === 'collapse'));
      if (k === 'preTransformScale2d') return void (s.scale = v);
      if (k === 'transitionProperty') return void (s.transitionProperty = v.replace('pre-transform-scale2d', 'scale'));
      if (k === 'uiScale') return void (s.zoom = v);
      if (k === 'fontWeight' && v === 'semi-bold') v = '600';
      if (k === 'saturation' || k === 'brightness') return void (s.filter = `saturate(${this.raw.saturation ?? 1}) brightness(${this.raw.brightness ?? 1})`);
      if (k === 'backgroundImage' || k === 'washColor') return this.paint();
      if (!same.has(k)) return report(`style ${k} is not in the preview`);
      const before = s[k];
      s[k] = v;
      if (s[k] === '' || (s[k] === before && before === '')) report(`style ${k}: "${v}" was refused`);
      if (this.wash && k.startsWith('background')) this.paint();
    }
    hidden(yes) { this.el.style.display = yes ? 'none' : this.paneltype === 'Label' ? '' : this.dir === 'none' ? 'grid' : 'flex'; }
    paint() {
      const s = this.el.style, img = this.raw.backgroundImage;
      if (!img) return;
      this.wash = this.raw.washColor && this.raw.washColor !== 'none';
      const u = `url("${url(img)}")`;
      if (this.wash) { // a solid wash replaces the picture's colours and keeps its shape
        s.backgroundImage = 'none'; s.backgroundColor = this.raw.washColor;
        s.maskImage = u; s.maskSize = this.raw.backgroundSize ?? 'auto'; s.maskPosition = 'center'; s.maskRepeat = 'no-repeat';
      } else s.backgroundImage = u;
    }
    SetImage(src) { this.el.style.backgroundImage = `url("${url(src)}")`; }
    get text() { return this._text ?? ''; }
    set text(v) { this._text = v; this.el.textContent = v; }
    set hittest(v) { this.el.style.pointerEvents = v ? 'auto' : 'none'; if (!v) this.kids.forEach(k => k.el.style.pointerEvents = 'auto'); }
    set hittestchildren(v) { }
    SetPanelEvent(name, fn) {
      const dom = { onactivate: 'click', onmouseover: 'mouseenter', onmouseout: 'mouseleave', onmousedown: 'mousedown', onmouseup: 'mouseup' }[name];
      if (this.events[dom]) this.el.removeEventListener(dom, this.events[dom]);
      this.el.addEventListener(dom, this.events[dom] = fn);
      if (dom === 'click') this.el.style.cursor = 'pointer';
    }
    ClearPropertyFromCode(name) {
      const k = name.replace(/-([a-z])/g, (_, c) => c.toUpperCase());
      delete this.raw[k];
      if (k === 'preTransformScale2d') this.el.style.scale = ''; else if (k === 'brightness' || k === 'saturation') this.el.style.filter = ''; else this.el.style[k] = '';
    }
    SetAttributeString() { }
    IsValid() { return this.valid; }
    GetParent() { return this.parent; }
    GetChildCount() { return this.kids.length; }
    GetChild(i) { return this.kids[i]; }
    FindChildTraverse(id) { for (const k of this.kids) { if (k.id === id) return k; const f = k.FindChildTraverse(id); if (f) return f; } return null; }
    FindChildrenWithClassTraverse(c) { return this.kids.filter(k => k.cls === c); }
    DeleteAsync() { this.valid = false; this.parent.kids.splice(this.parent.kids.indexOf(this), 1); this.el.remove(); }
  }

  const root = new Panel('Panel', null, 'Hud');
  hudEl.append(root.el);
  root.el.style.width = '100%'; root.el.style.height = '100%';
  const context = new Panel('Panel', root, 'Bootstrap');
  const subtitles = new Panel('Panel', root, 'HudSubtitles');
  let onCaptions = () => {}, cursor = false, dropped = 0;

  // Six captions at most, each gone after a fifth of a second: the limits of the real caption box that carries the messages.
  function caption(text) {
    if (subtitles.kids.length >= 6) { dropped++; report('a caption was lost: more than six at once'); return; }
    const box = new Panel('Panel', subtitles, ''), label = new Panel('Label', box, '');
    label.cls = 'ForWorld'; label.text = text;
    onCaptions();
    setTimeout(() => box.DeleteAsync(), 200);
  }

  globalThis.$ = {
    CreatePanel: (type, parent, id) => new Panel(type, parent, id),
    Msg: (...a) => { const t = a.join(''); if (/fail|threw|reject|not found|not enough|unknown|no handler/i.test(t)) report(t); },
    Schedule: (sec, fn) => setTimeout(fn, sec * 1000),
    GetContextPanel: () => context,
    RegisterForUnhandledEvent: (name, fn) => { onCaptions = fn; },
    DispatchEvent: (name, a) => {
      if (name !== 'CitadelConCommand') { cursor = /true|1/.test(String(a)) || /Cursor/.test(name) ? a : cursor; return; }
      if (a.startsWith('dw_ui')) setTimeout(() => fetch('/command', { method: 'POST', body: a }), LATENCY / 2);
    },
  };

  function fit() {
    // Panorama lays everything out 1080 units high and scales the result.
    const k = innerHeight / 1080;
    hudEl.style.height = '1080px'; hudEl.style.width = innerWidth / k + 'px'; hudEl.style.transform = `scale(${k})`;
  }
  addEventListener('resize', fit);

  return {
    root, problems,
    get dropped() { return dropped; },
    async ready() {
      fit();
      for (const i of await (await fetch('/pool.json')).json()) icons[i.icon] = i.id;
      await Promise.all(['700 20px "Retail Demo"', '700 20px Radiance'].map(f => document.fonts.load(f)));
    },
    listen() {
      const poll = async () => { for (const t of await (await fetch('/captions')).json()) setTimeout(() => caption(t), LATENCY / 2); setTimeout(poll, 12); };
      poll();
    },
  };
})();
