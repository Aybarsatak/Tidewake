// Reads articles through the wiki's public API and shows only the article itself.
'use strict';
const SITE = 'https://deepwoken.fandom.com', $ = id => document.getElementById(id);
const main = $('main'), q = $('q'), hits = $('hits'), back = $('back'), pin = $('pin');
const START = ['Weapons', 'Mantras', 'Talents', 'Equipment', 'Enchantments', 'Races', 'Oaths', 'Bells', 'Locations', 'Monsters', 'Attributes', 'Controls'];
let trail = [], current = null, ticket = 0, timer = 0;

const load = k => { try { return JSON.parse(localStorage.getItem(k)) || []; } catch (e) { return []; } };
const save = (k, v) => { try { localStorage.setItem(k, JSON.stringify(v)); } catch (e) {} };
const el = (tag, props, ...kids) => { const n = Object.assign(document.createElement(tag), props || {}); n.append(...kids); return n; };
const wikiUrl = t => SITE + '/wiki/' + encodeURIComponent(t.replace(/ /g, '_'));
const link = t => { const a = el('a', { href: wikiUrl(t), textContent: t }); a.dataset.page = t; return a; };
const row = list => el('div', { className: 'links' }, ...list.map(link));

async function api(params) {
  const u = SITE + '/api.php?' + new URLSearchParams(Object.assign({ format: 'json', formatversion: 2, origin: '*' }, params));
  const stop = new AbortController(), t = setTimeout(() => stop.abort(), 15000);
  try {
    const r = await fetch(u, { signal: stop.signal });
    if (!r.ok) throw new Error('HTTP ' + r.status);
    return await r.json();
  } finally { clearTimeout(t); }
}

// "/wiki/Some_Page#Part" -> { page, part }, or null for links that aren't wiki articles
function target(href) {
  let u; try { u = new URL(href, SITE + '/wiki/'); } catch (e) { return null; }
  if (u.origin !== SITE || !u.pathname.startsWith('/wiki/') || u.search.includes('action=')) return null;
  let p; try { p = decodeURIComponent(u.pathname.slice(6)).replace(/_/g, ' '); } catch (e) { return null; }
  if (/^(File|Special|User|User talk|Talk|Template|Message Wall|User blog|Help):/i.test(p)) return null;
  let part = ''; try { part = decodeURIComponent(u.hash.slice(1)); } catch (e) {}
  return { page: p, part };
}

function clean(html) {
  const doc = new DOMParser().parseFromString(html, 'text/html'), b = doc.body;
  b.querySelectorAll('script,style,noscript,iframe,object,embed,form,input,link,meta,base,.mw-editsection,.toc,#toc,.navbox,.mw-empty-elt,.printfooter').forEach(n => n.remove());
  b.querySelectorAll('*').forEach(n => {
    for (const a of [...n.attributes]) if (/^on/i.test(a.name) || a.name === 'srcset') n.removeAttribute(a.name);
  });
  b.querySelectorAll('img').forEach(i => {
    const s = i.getAttribute('data-src'); if (s) i.setAttribute('src', s);
    if (!/^https:/.test(i.getAttribute('src') || '')) return i.remove();
    i.setAttribute('loading', 'lazy');
  });
  b.querySelectorAll('a[href]').forEach(a => {
    const raw = a.getAttribute('href');
    if (raw.startsWith('#')) { a.dataset.part = raw.slice(1); return; }
    const t = target(raw);
    if (t && !a.classList.contains('new')) { a.dataset.page = t.page; a.dataset.part = t.part; a.href = wikiUrl(t.page); return; }
    let u = null; try { u = new URL(raw, SITE); } catch (e) {}
    if (!u || a.classList.contains('new') || !/^https?:$/.test(u.protocol)) a.removeAttribute('href');
    else { a.href = u.href; a.target = '_blank'; a.rel = 'noopener'; }
  });
  // Fandom's tab boxes normally need its own scripts, so rebuild them.
  b.querySelectorAll('.tabber').forEach(box => {
    const heads = [...box.querySelectorAll('.wds-tabs__tab')].filter(n => n.closest('.tabber') === box);
    const panes = [...box.querySelectorAll('.wds-tab__content')].filter(n => n.closest('.tabber') === box);
    if (!heads.length || heads.length !== panes.length) return;
    const bar = el('div', { className: 'tabs' }); bar.setAttribute('role', 'tablist');
    heads.forEach((h, i) => {
      const t = el('button', { type: 'button', textContent: h.textContent.trim() });
      t.setAttribute('role', 'tab'); t.setAttribute('aria-selected', i === 0); bar.append(t); panes[i].hidden = i !== 0;
    });
    const old = heads[0].closest('.wds-tabs__wrapper') || heads[0].parentElement; old.replaceWith(bar);
  });
  return b;
}

function busy(text) { main.replaceChildren(el('p', { className: 'muted', textContent: text })); }

function failed(title) {
  const site = el('a', { href: title ? wikiUrl(title) : SITE, target: '_blank', textContent: 'open it in your browser' });
  main.replaceChildren(el('h1', { textContent: "The wiki didn't answer" }),
    el('p', {}, 'Check your internet connection and try again, or ', site, '.'),
    el('button', { type: 'button', textContent: 'Try again', onclick: () => title ? open(title, '', true) : home() }));
}

function jump(part) {
  const n = part && (document.getElementById(part) || document.getElementById(part.replace(/ /g, '_')));
  if (n) n.scrollIntoView(); else main.scrollTop = 0;
}

async function open(title, part, stay) {
  const mine = ++ticket; closeHits();
  if (!stay && current) trail.push({ view: current, y: main.scrollTop });
  busy('Loading ' + title + '...');
  try {
    const j = await api({ action: 'parse', page: title, prop: 'text|sections', redirects: 1, disableeditsection: 1 });
    if (mine !== ticket) return;
    if (j.error) {
      if (j.error.code === 'missingtitle') return search(title, true);
      throw new Error(j.error.code);
    }
    const name = j.parse.title; current = name;
    const tops = (j.parse.sections || []).filter(s => +s.toclevel === 1);
    const toc = el('nav', { className: 'links toc' }, ...tops.map(s => {
      const a = el('a', { href: '#' }); a.textContent = new DOMParser().parseFromString(s.line, 'text/html').body.textContent; a.dataset.part = s.anchor; return a;
    }));
    const page = el('div', { id: 'page' }, ...clean(j.parse.text).childNodes);
    const credit = el('p', { className: 'credit' }, 'From ', el('a', { href: wikiUrl(name), target: '_blank', textContent: name + ' on the Deepwoken Wiki' }),
      ' (Fandom), by its contributors, ', el('a', { href: 'https://www.fandom.com/licensing', target: '_blank', textContent: 'CC BY-SA' }), '.');
    main.replaceChildren(el('h1', { textContent: name }), ...(tops.length > 1 ? [toc] : []), page, credit);
    save('recent', [name, ...load('recent').filter(x => x !== name)].slice(0, 8));
    bar(); jump(part);
  } catch (e) { if (mine === ticket) { current = title; bar(); failed(title); } }
}

async function search(text, missing) {
  const mine = ++ticket; closeHits();
  if (!missing && current) trail.push({ view: current, y: main.scrollTop });
  busy('Searching for ' + text + '...');
  try {
    const j = await api({ action: 'query', list: 'search', srsearch: text, srlimit: 30, srprop: '' });
    if (mine !== ticket) return;
    const list = ((j.query || {}).search || []).map(x => x.title);
    current = '?' + text; bar();
    main.replaceChildren(el('h1', { textContent: list.length ? 'Results for "' + text + '"' : 'Nothing found for "' + text + '"' }),
      list.length ? row(list) : el('p', { className: 'muted', textContent: 'Check the spelling or try a shorter word.' }));
    main.scrollTop = 0;
  } catch (e) { if (mine === ticket) failed(null); }
}

function home(stay) {
  ticket++; closeHits();
  if (!stay && current) trail.push({ view: current, y: main.scrollTop });
  current = null; bar();
  const pins = load('pins'), recent = load('recent'), out = [el('h1', { textContent: 'Deepwoken Wiki' })];
  if (pins.length) out.push(el('h2', { textContent: 'Pinned' }), row(pins));
  if (recent.length) out.push(el('h2', { textContent: 'Recently read' }), row(recent));
  out.push(el('h2', { textContent: 'Browse' }), row(START));
  main.replaceChildren(...out); main.scrollTop = 0;
}

function bar() {
  back.disabled = !trail.length && !current;
  const article = current && current[0] !== '?'; pin.hidden = !article;
  const on = article && load('pins').includes(current);
  pin.setAttribute('aria-pressed', !!on); pin.textContent = on ? 'Pinned' : 'Pin';
}

function closeHits() { clearTimeout(timer); hits.hidden = true; hits.replaceChildren(); }

back.onclick = async () => {
  const t = trail.pop();
  if (!t) return home(true);
  if (t.view[0] === '?') await search(t.view.slice(1), true); else await open(t.view, '', true);
  main.scrollTop = t.y;
};
$('home').onclick = () => home();
pin.onclick = () => { const p = load('pins'); save('pins', p.includes(current) ? p.filter(x => x !== current) : [...p, current]); bar(); };
q.oninput = () => {
  clearTimeout(timer); const text = q.value.trim();
  if (text.length < 2) return closeHits();
  timer = setTimeout(async () => {
    try {
      const j = await api({ action: 'opensearch', search: text, limit: 8, namespace: 0 });
      if (q.value.trim() !== text || document.activeElement !== q) return;
      hits.replaceChildren(...(j[1] || []).map(t => el('li', {}, link(t)))); hits.hidden = !(j[1] || []).length;
    } catch (e) {}
  }, 180);
};
q.onkeydown = e => {
  const all = [...hits.querySelectorAll('a')], i = all.findIndex(a => a.classList.contains('on'));
  if (e.key === 'Escape') return closeHits();
  if ((e.key !== 'ArrowDown' && e.key !== 'ArrowUp') || !all.length) return;
  e.preventDefault(); if (i >= 0) all[i].classList.remove('on');
  const n = e.key === 'ArrowDown' ? (i + 1) % all.length : (i <= 0 ? all.length : i) - 1;
  all[n].classList.add('on'); all[n].scrollIntoView({ block: 'nearest' });
};
$('form').onsubmit = e => {
  e.preventDefault(); const on = hits.querySelector('a.on'), text = q.value.trim();
  if (on) open(on.dataset.page); else if (text) search(text);
  q.value = ''; q.blur();
};
document.addEventListener('click', e => {
  if (!e.target.closest('#form')) closeHits();
  const tab = e.target.closest('[role=tab]');
  if (tab) {
    const all = [...tab.parentElement.children], box = tab.closest('.tabber'), panes = [...box.querySelectorAll('.wds-tab__content')].filter(n => n.closest('.tabber') === box);
    all.forEach((t, i) => { t.setAttribute('aria-selected', t === tab); panes[i].hidden = t !== tab; });
    return;
  }
  const a = e.target.closest('a'); if (!a) return;
  if (a.dataset.page) { e.preventDefault(); q.value = ''; open(a.dataset.page, a.dataset.part); }
  else if (a.dataset.part) { e.preventDefault(); jump(decodeURIComponent(a.dataset.part)); }
});

// "bg-panel-field-line-text-muted-accent" as six-digit hex colours, sent by Tidewake
function setTheme(t) {
  const c = String(t || '').split('-'); if (c.length !== 7 || !c.every(x => /^[0-9a-f]{6}$/i.test(x))) return;
  const root = document.documentElement.style;
  ['bg', 'panel', 'field', 'line', 'text', 'muted', 'accent'].forEach((n, i) => root.setProperty('--' + n, '#' + c[i]));
  root.colorScheme = parseInt(c[0].slice(0, 2), 16) > 127 ? 'light' : 'dark';
}
setTheme(new URLSearchParams(location.search).get('theme'));
home(true);
