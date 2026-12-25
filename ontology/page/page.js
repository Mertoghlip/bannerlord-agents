{
const { MINE, LONGEST, empty, wording, digest, approved, wrong, closure, sha } = Onto;
const $ = i => document.getElementById(i);
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const KIND = { rule: 'Rule', decision: 'Decision', term: 'Term', setting: 'Setting', fact: 'Fact' };
const COLOURS = ['#0a5cff', '#e6261f', '#00914f', '#8a3ffc', '#d6127e', '#b35c00'];
// a pack holds many new entries, units and areas in one document, as the command center brings them; what has a document of its own counts before it
const LIVE = ['entries', 'units', 'areas', 'meta', 'packs', 'plan', 'review', 'notes'], raw = Object.fromEntries(LIVE.map(c => [c, new Map]));
const S = { entries: new Map, units: new Map, areas: new Map, meta: new Map, plan: new Map, review: new Map, notes: new Map }, got = new Set;
const ui = { tab: 'campaign', subs: { campaign: 'rules', battle: 'plan', lieutenant: 'rules' }, typed: {}, open: null, q: '', kind: '', form: null, kept: {}, groups: null, part: null };
let db = null, undo = null, timer = 0, queued = false;

const day = d => { const m = /^(\d{4})-(\d\d)-(\d\d)/.exec(d || ''); return m ? new Date(+m[1], m[2] - 1, +m[3]).toLocaleDateString('en-US', { month: 'short', day: 'numeric' }) : ''; };
const today = () => { const d = new Date, p = n => String(n).padStart(2, '0'); return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`; };
const n = (k, one, many) => `${k} ${k === 1 ? one : many}`;
const list = m => [...m.values()].sort((a, b) => (a.order ?? 1e6) - (b.order ?? 1e6) || (a.id < b.id ? -1 : 1));
const every = () => list(S.entries).filter(e => !e.removed);
// a tab for each agent. An area names its side, and so can an entry; one marked "both" (choices, facts about the game) shows an entry where a part of that side leans on it, or everywhere when none does
const TABS = {
  campaign: { name: 'Campaign agent', lead: 'What the tools of the agent that rules a realm on the campaign map must do, said in short entries. Change one, and the code is built again from it.' },
  battle: { name: 'Battle agent', lead: 'The agent that commands formations in a battle: how it is meant to work, step by step, and the entries its tools are built from.' },
  lieutenant: { name: 'Lieutenant', lead: 'My own helper in my own realm: whose word counts for it, what it may do with my gold, and how it keeps the garrisons.' }
};
// each tab has pages of its own; the first one is where it opens
const PAGES = { campaign: { rules: 'Rules and entries', decisions: 'Decisions', notes: 'Build notes' }, battle: { plan: 'The plan', decisions: 'Decisions', notes: 'Build notes', rules: 'Rules and entries' }, lieutenant: { rules: 'Rules and entries', decisions: 'Decisions', notes: 'Build notes' } };
const first = t => Object.keys(PAGES[t])[0], page = () => PAGES[ui.tab][ui.subs[ui.tab]] ? ui.subs[ui.tab] : first(ui.tab);
const unitSide = u => u.side || S.areas.get(S.entries.get(u.entries?.[0])?.area)?.side || 'campaign';
let sides = new Map;
function sort() {
  const all = Object.keys(TABS), by = Object.fromEntries(all.map(t => [t, new Set]));
  for (const u of S.units.values()) for (const i of closure(u.entries || [], S.entries)) by[unitSide(u)]?.add(i);
  sides = new Map([...S.entries.values()].map(e => { const a = e.side || S.areas.get(e.area)?.side || 'campaign', on = all.filter(t => by[t].has(e.id)); return [e.id, a !== 'both' ? [a] : on.length ? on : all]; }));
}
const here = e => !!sides.get(e.id)?.includes(ui.tab);
const live = () => every().filter(here);
const units = () => list(S.units).filter(u => unitSide(u) === ui.tab);
const areasHere = () => list(S.areas).filter(a => ['both', ui.tab].includes(a.side || 'campaign'));
const mine = e => MINE.includes(e.kind);
// a rule a chat settled on my word counts for building, and still comes to me to look over
const CHAT = { 'battle-agent': "battle agent's chat", 'campaign-agents': 'campaign chat', lieutenant: 'lieutenant chat', testing: 'Testing chat', tester: 'Tester chat', 'my-game': 'My game chat', 'command-center': 'command center' }, who = by => CHAT[by] || by;
const byAgent = e => mine(e) && approved(e) && e.approval.by !== 'owner';
const forYou = e => !e.removed && (!empty(e.open) || (mine(e) && (!approved(e) || byAgent(e)))) && !e.remark;
const unsettled = e => !approved(e) || !empty(e.open) || !!e.remark;
const inProject = e => (S.meta.get('project')?.entries || {})[e.id] === digest(e);
const colour = area => { const a = []; for (const u of units()) { const x = S.entries.get(u.entries?.[0])?.area; if (x && !a.includes(x)) a.push(x); } const i = a.indexOf(area); return i < 0 ? 'var(--other)' : COLOURS[i % COLOURS.length]; };
const name = u => u.title || u.what;
const usedBy = id => every().filter(e => [...(e.uses || []), ...(e.because || [])].includes(id));
const builtInto = id => list(S.units).filter(u => closure(u.entries || [], S.entries).includes(id));

// ---------- drawing ----------
function stops(u) {
  const ids = closure(u.entries || [], S.entries), wait = ids.filter(i => !approved(S.entries.get(i)));
  const was = u.built?.entries, moved = was ? [...new Set([...ids, ...Object.keys(was)])].filter(i => !ids.includes(i) || was[i] !== digest(S.entries.get(i))) : [];
  const yours = wait.filter(i => mine(S.entries.get(i))).length;
  return [
    ['Rules approved', !wait.length ? 'ok' : 'ask', !wait.length ? `All ${ids.length}` : yours ? `${n(yours, 'waits', 'wait')} for you` : `${n(wait.length, 'waits', 'wait')} for the command center`],
    ['Built and tested', !was ? '' : moved.length ? 'ask' : 'ok', !was ? 'Not yet' : moved.length ? `Build again: ${n(moved.length, 'entry', 'entries')} changed since ${day(u.built.on)}` : `Done ${day(u.built.on)}`],
    ['In the project', u.project ? 'ok' : '', u.project ? `Since version ${u.project}` : 'Not yet'],
    ['In the game', u.game ? 'ok' : '', u.game || 'Not yet']
  ];
}
function drawLines() {
  const under = u => u.built || closure(u.entries || [], S.entries).every(i => approved(S.entries.get(i)));
  const all = units(), rest = all.filter(u => !under(u));
  $('lines').innerHTML = all.filter(under).map(u => {
    const s = stops(u);
    return `<div style="--c:${colour(S.entries.get(u.entries?.[0])?.area)}"><h3>${esc(name(u))}</h3><p class="small soft">${esc(u.title ? u.what : '')}</p><div class="track">${s.map(([t, k, x], i) =>
      `<div class="stop ${k} ${s[i + 1]?.[1] === 'ok' && k === 'ok' ? 'lit' : ''}"><i aria-hidden="true">${k === 'ok' ? '✓' : k === 'ask' ? '!' : ''}</i><b>${t}</b><span>${esc(x)}</span></div>`).join('')}</div></div>`;
  }).join('') + (rest.length ? `<div><h3>Not built yet, rules to approve first</h3><div class="next">${rest.map(u => {
    const ids = closure(u.entries || [], S.entries).filter(i => mine(S.entries.get(i))), ok = ids.filter(i => approved(S.entries.get(i))).length;
    return `<div><b>${esc(name(u))}</b><span class="bar"><i style="width:${ids.length ? 100 * ok / ids.length : 0}%"></i></span><small>${ok} of ${ids.length}</small></div>`;
  }).join('')}</div></div>` : '');
}
const links = ids => ids.map(i => `<button class="link" data-do="jump" data-id="${esc(i)}">${esc(S.entries.get(i)?.says || i + ' (not there any more)')}</button>`).join('');
const value = e => empty(e.value) ? '' : `${esc(e.value)}${e.unit ? ' ' + esc(e.unit) : ''}${empty(e.min) || empty(e.max) ? '' : `, from ${esc(e.min)} to ${esc(e.max)}`}`;
const CLASH = 'clash', TITLE = a => a === CLASH ? 'Contradictions to settle' : S.areas.get(a)?.title || a, ABOUT = a => a === CLASH ? 'places where your approvals and remarks pull apart. Each rule below is a proposal that settles one. Approve it, change it, or leave a remark if you want the other way.' : S.areas.get(a)?.about;
function drawAsks() {
  const w = live().filter(forYou), groups = new Map;
  // rules that pull apart with others stand together in a group of their own, first of all
  for (const e of w) { const g = e.clash ? CLASH : e.area; groups.set(g, [...(groups.get(g) || []), e]); }
  const order = [CLASH, ...list(S.areas).map(a => a.id), ...groups.keys()].filter((a, i, all) => groups.has(a) && all.indexOf(a) === i);
  // when the group being read is done, the next one opens by itself; a group closed by hand stays closed
  if (order.length && (!ui.groups || (ui.groups.length && !ui.groups.some(g => order.includes(g))))) ui.groups = [order[0]];
  $('waithead').textContent = w.length ? `${n(w.length, 'entry waits', 'entries wait')} for you` : planHere().some(partWaits) ? 'No entry waits for you' : 'Nothing waits for you';
  $('waitnote').textContent = w.length ? (order.length > 1 ? `They stand in ${order.length} groups. Press a group's name to open it; the next one opens when a group is done. ` : '') + 'A rule is only built once you have approved its wording. If one is wrong or unclear, change it or leave a remark.' + (w.some(e => e.flag) ? ' A yellow note marks the ones to look at more closely; the others say what the orders do today.' : '') : 'Every rule and decision here has your approval.';
  $('asks').innerHTML = order.map(a => {
    const es = groups.get(a), open = ui.groups.includes(a), marked = es.filter(e => e.flag || e.open).length, plain = es.filter(easy), id = esc(a);
    return `<section class="grp"><button class="grph" id="g-${id}" data-do="group" data-id="${id}" aria-expanded="${open}"><b>${esc(TITLE(a))}</b><span>${es.length} ${es.length === 1 ? 'waits' : 'wait'}${marked ? `, ${marked} to look at` : ''}</span></button>${open ? `${ABOUT(a) ? `<p class="small abt">${esc(ABOUT(a))}</p>` : ''}${es.map(ask).join('')}
    ${plain.length > 1 || (a !== CLASH && es.length > 1) ? `<div class="ask1"><div class="acts">${plain.length > 1 ? `<button class="b go" id="okall-${id}" data-do="approveall" data-id="${id}">Approve the ${plain.length}${plain.length < es.length ? ' without a yellow note' : ' above'}</button>` : ''}${a !== CLASH && es.length > 1 && plain.length < es.length ? `<button class="b" id="okevery-${id}" data-do="approveall" data-id="${id}" data-i="1">Approve all ${es.length}, yellow notes too</button>` : ''}</div></div>` : ''}` : ''}</section>`;
  }).join('');
}
const easy = e => empty(e.open) && !e.flag && !wrong(e, S.entries).length;
const ask = e => {
  const id = esc(e.id), set = (e.uses || []).map(i => S.entries.get(i)).filter(x => x?.kind === 'setting');
  return `<article class="ask1"><p class="says">${esc(e.says)}</p>${byAgent(e) ? `<p class="small soft">Decided by the ${who(e.approval.by)} on your word. It builds on it unless you say otherwise.</p>` : ''}${e.flag ? `<p class="flag">${esc(e.flag)}</p>` : ''}${e.example ? `<p><b>Example.</b> ${esc(e.example)}</p>` : ''}${set.length ? `<ul class="nums">${set.map(x => `<li>${esc(x.says)} <b>${value(x)}</b></li>`).join('')}</ul>` : ''}${e.note ? `<p class="small">${esc(e.note)}</p>` : ''}
    ${e.open ? `<p><b>Question for you.</b> ${esc(e.open)}</p>` : ''}
    <div class="acts">${e.open ? '' : `<button class="b go" id="ok-${id}" data-do="approve" data-id="${id}">Approve</button>`}<button class="b" id="ch-${id}" data-do="edit" data-id="${id}">Change</button><button class="b" id="re-${id}" data-do="remark" data-id="${id}">${e.open ? 'Answer' : 'Leave a remark'}</button></div></article>`;
};
function tag(e) {
  if (e.remark) return ['Your remark waits', 0];
  if (e.open) return ['Question for you', 1];
  if (!approved(e)) return mine(e) ? ['Waits for you', 1] : ['Waits for the command center', 0];
  if (byAgent(e)) return [`Decided by the ${who(e.approval.by)}`, 1];
  if (!inProject(e)) return ['Not in the project yet', 0];
  return null;
}
function details(e) {
  const by = usedBy(e.id).map(x => x.id), into = builtInto(e.id), a = e.approval, ok = approved(e);
  const rows = [
    ['Value', value(e)], ['Example', esc(e.example)], ['Question for you', esc(e.open)], ['Your remark', esc(e.remark?.text)],
    ['Leans on', links(e.uses || [])], ['Because of', links(e.because || [])], ['Used by', links(by)], ['Built into', esc(into.map(name).join(', '))],
    ['Known from', e.kind === 'fact' ? esc({ read: "Read in the game's code", seen: 'Seen in play', tried: 'Tried on purpose', disputed: 'Disputed' }[e.known_from] || '') + (e.where ? ': ' + esc(e.where) : '') + (e.version ? ` (game ${esc(e.version)})` : '') : ''],
    ['Look at this', !approved(e) ? esc(e.flag) : ''], ['Note', esc(e.note)],
    ['Approved', ok ? `${a.by === 'owner' ? 'By you' : a.by === 'command-center' && !mine(e) ? 'By the command center' : `By the ${who(a.by)}, on your word; for you to look over`}, ${day(a.on)}` : a ? 'An earlier wording was, this one not yet' : 'Not yet'],
    ['Id', esc(e.id)]
  ].filter(r => r[1]);
  const old = [...(e.history || [])].reverse().map((h, i) => `<div class="old small"><p>${h.at ? esc(day(h.at)) + ': ' : ''}${esc(h.entry.says)}${empty(h.entry.value) ? '' : ` <b>${esc(h.entry.value)}</b>`}</p><button class="link" data-do="putback" data-id="${esc(e.id)}" data-i="${e.history.length - 1 - i}">Put this wording back</button></div>`).join('');
  return `<div class="more"><dl>${rows.map(r => `<dt>${r[0]}</dt><dd>${r[1]}</dd>`).join('')}</dl>
    <div class="acts">${(!ok || byAgent(e)) && !e.open ? `<button class="b go" id="dok-${esc(e.id)}" data-do="approve" data-id="${esc(e.id)}">Approve</button>` : ''}<button class="b" id="dch-${esc(e.id)}" data-do="edit" data-id="${esc(e.id)}">Change</button><button class="b" id="dre-${esc(e.id)}" data-do="remark" data-id="${esc(e.id)}">Leave a remark</button><button class="b quiet" id="drm-${esc(e.id)}" data-do="remove" data-id="${esc(e.id)}">Remove</button></div>
    ${old ? `<details><summary>Earlier wordings</summary>${old}</details>` : ''}</div>`;
}
function drawList() {
  const q = ui.q.toLowerCase().split(/\s+/).filter(Boolean), all = live();
  const hit = e => (!ui.kind || (ui.kind === '!' ? unsettled(e) : e.kind === ui.kind)) && q.every(w => [e.id, e.says, e.example, e.note, KIND[e.kind]].join(' ').toLowerCase().includes(w));
  const show = all.filter(hit), areas = areasHere();
  for (const e of all) if (!areas.some(a => a.id === e.area)) areas.push({ id: e.area, title: e.area });
  const gone = [...S.entries.values()].filter(e => e.removed && here(e) && !ui.q && !ui.kind);
  $('list').innerHTML = areas.map(a => {
    const es = show.filter(e => e.area === a.id);
    return es.length ? `<div class="area" style="--c:${colour(a.id)}"><h3>${esc(a.title || a.id)}</h3><p class="soft small">${esc(a.about)}</p>${es.map(e => {
      const t = tag(e), open = ui.open === e.id;
      return `<div class="e" id="e-${esc(e.id)}"><button class="row" id="r-${esc(e.id)}" data-do="open" data-id="${esc(e.id)}" aria-expanded="${open}"><span class="dot ${approved(e) ? 'full' : ''}"></span><span><span class="t">${esc(e.says)}</span><small>${esc(KIND[e.kind] || e.kind)}${value(e) ? ': ' + value(e) : ''}</small></span>${t ? `<span class="tag ${t[1] ? 'y' : ''}">${t[0]}</span>` : ''}</button>${open ? details(e) : ''}</div>`;
    }).join('')}</div>` : '';
  }).join('') + (gone.length ? `<div class="area" style="--c:var(--pale)"><h3>Removed</h3>${gone.map(e => `<div class="e"><p style="padding-top:12px"><s>${esc(e.says)}</s></p><button class="link" id="back-${esc(e.id)}" data-do="restore" data-id="${esc(e.id)}" style="min-height:44px">Put it back</button></div>`).join('')}</div>` : '')
    || (all.length ? '<p id="none">No entry matches. Try fewer words, or choose All kinds.</p>' : `<p id="none">${ui.tab === 'battle' ? 'No entries yet. The battle chat is writing the first ones.' : 'No entries yet. Add the first one, or ask the command center to fill the page.'}</p>`);
  const later = all.filter(e => !inProject(e)).length + [...S.entries.values()].filter(e => e.removed && here(e) && (S.meta.get('project')?.entries || {})[e.id]).length, p = S.meta.get('project');
  $('project').textContent = !p ? '' : `${all.length} entries. ` + (later ? `${n(later, 'change here is', 'changes here are')} not in the project yet; the command center last took changes over on ${day(p.at)}.` : `The project has them all, as of ${day(p.at)}.`);
}
function draw() {
  queued = false;
  if (!LIVE.every(c => got.has(c))) return;
  sort();
  const box = document.activeElement, at = box?.id, caret = box?.tagName === 'TEXTAREA' ? [box.selectionStart, box.selectionEnd] : null, w = live().filter(forYou).length;
  const again = units().filter(u => u.built && stops(u)[1][1] === 'ask').length, parts = planHere().filter(partWaits).length;
  for (const t of Object.keys(TABS)) {
    const k = every().filter(e => sides.get(e.id)?.includes(t) && forYou(e)).length + list(S.plan).filter(x => x.side === t && partWaits(x)).length + ['review', 'notes'].flatMap(c => list(S[c])).filter(x => x.side === t && cardWaits(x)).length;
    $('tab-' + t).setAttribute('aria-selected', ui.tab === t); $('tab-' + t).tabIndex = ui.tab === t ? 0 : -1;
    $('tab-' + t).innerHTML = `${TABS[t].name}${k ? `<span class="n">${k}<span class="sr"> waiting for you</span></span>` : ''}`;
  }
  const kinds = [w ? n(w, 'entry', 'entries') : '', parts ? n(parts, 'part of the plan', 'parts of the plan') : '', ...['review', 'notes'].map(c => { const k = cards(c).filter(cardWaits).length; return k ? c === 'review' ? n(k, 'decision', 'decisions') : n(k, 'build note', 'build notes') : ''; })].filter(Boolean);
  const wait = kinds.length > 1 ? kinds.slice(0, -1).join(', ') + ' and ' + kinds.at(-1) : kinds[0] || '';
  $('lead').textContent = TABS[ui.tab].lead + ' ' + (wait ? `Right now ${wait} ${/^1 [^,]*$/.test(wait) && kinds.length === 1 ? 'waits' : 'wait'} for you` : 'Right now nothing waits for you') + (again ? `, and ${n(again, 'part has', 'parts have')} to be built again.` : '.');
  const st = S.meta.get(ui.tab === 'campaign' ? 'status' : 'status-' + ui.tab);
  const pg = page(), rules = pg === 'rules';
  $('sofar').hidden = $('to-sofar').hidden = !st || !rules;
  $('waiting').hidden = !rules || !live().length; $('entries').hidden = $('lines').hidden = !rules;
  $('nav').hidden = ui.tab === 'battle' || !rules;
  const open = { plan: parts, decisions: cards('review').filter(cardWaits).length, notes: cards('notes').filter(cardWaits).length, rules: w };
  $('subs').innerHTML = Object.entries(PAGES[ui.tab]).map(([k, t]) => `<button role="tab" id="sub-${k}" data-do="sub" data-id="${k}" aria-selected="${pg === k}">${t}${open[k] ? `<span class="n">${open[k]}<span class="sr"> for you</span></span>` : ''}</button>`).join('');
  $('sofardate').textContent = st ? `As of ${day(st.on)}` : '';
  $('points').innerHTML = (st?.points || []).map(p => `<div><h3>${esc(p.title)}</h3><p>${esc(p.text)}</p></div>`).join('');
  drawPlan(); drawCards();
  drawLines(); drawAsks(); drawList();
  if (at && document.activeElement?.id !== at && !$('dlg').open) { $(at)?.focus({ preventScroll: true }); if (caret) $(at)?.setSelectionRange?.(...caret); }
}
function merge() {
  for (const c of ['entries', 'units', 'areas', 'plan']) {
    S[c] = new Map;
    for (const p of raw.packs.values()) for (const [id, d] of Object.entries(p[c] || {})) S[c].set(id, { ...d, id });
    for (const [id, d] of raw[c]) S[c].set(id, d);
  }
  S.meta = raw.meta; S.review = raw.review; S.notes = raw.notes;
}

// ---------- the plan ----------
const partText = p => sha(`${p.title}\n${p.text}`).slice(0, 16), partOk = p => p.approval?.by === 'owner' && p.approval.text === partText(p), partAgent = p => p.approval && p.approval.by !== 'owner' && p.approval.text === partText(p), partWaits = p => !p.removed && !partOk(p) && !p.remark && p.state !== 'done';
const planHere = () => list(S.plan).filter(p => p.side === ui.tab && !p.removed);
const paras = t => String(t || '').split(/\n\s*\n/).map(x => `<p>${esc(x)}</p>`).join('');
const STATE = { done: 'Done', work: 'In work', next: 'Next', later: 'Later' };
function part(p) {
  const id = esc(p.id), q = p.group === 'open', ok = partOk(p);
  return `<article class="part ${p.group === 'steps' ? 'step st-' + (p.state || 'later') : ''}" id="p-${id}"><h4>${esc(p.title)}${p.group === 'steps' ? `<span class="tag ${p.state === 'next' ? 'y' : ''}">${STATE[p.state] || 'Later'}</span>` : ''}${p.fresh && !ok && !p.remark ? `<span class="tag">${p.fresh === 'new' ? 'New' : 'Changed'}</span>` : ''}</h4>${partAgent(p) ? `<p class="small soft">Decided by the ${who(p.approval.by)} on your word.</p>` : ''}${(p.you_wrote || []).map(t => `<details class="wrote"><summary>Answers your remark</summary><p>${esc(t)}</p></details>`).join('')}${paras(p.text)}
    ${p.needs ? `<p class="small"><b>Needs from you:</b> ${esc(p.needs)}</p>` : ''}${p.remark ? `<p class="flag"><b>Your ${q ? 'answer' : 'remark'}:</b> ${esc(p.remark.text)}</p>` : ''}
    <div class="acts">${ok ? `<span class="okd">${q ? 'You chose the recommendation' : 'Approved'}, ${day(p.approval.on)}</span>` : p.state === 'done' ? '' : `<button class="b go" id="pok-${id}" data-do="partok" data-id="${id}">${q ? 'Go with the recommendation' : 'Approve'}</button>`}<button class="b" id="pre-${id}" data-do="partremark" data-id="${id}">${p.remark ? 'Change your ' + (q ? 'answer' : 'remark') : q ? 'Answer it yourself' : 'Leave a remark'}</button><button class="b quiet" id="pch-${id}" data-do="partedit" data-id="${id}">Change the text</button></div></article>`;
}
function drawPlan() {
  const ps = planHere(), m = S.meta.get('plan-' + ui.tab), of = g => { const x = ps.filter(p => p.group === g); return g === 'open' ? [...x.filter(partWaits), ...x.filter(p => !partWaits(p))] : x; };
  $('plan').hidden = page() !== 'plan';
  $('planlead').textContent = m?.lead || (ps.length ? '' : 'The battle chat is working on the plan. Its parts will stand here for you to read, change and approve one by one.');
  $('plandate').textContent = m?.on ? `As of ${day(m.on)}` : '';
  const block = (g, title, about) => of(g).length ? `<div class="pg"><h3>${title}</h3>${about ? `<p class="soft">${about}</p>` : ''}<div class="${g}">${of(g).map(part).join('')}</div>${g !== 'open' && of(g).filter(partWaits).length > 1 ? `<div class="acts all"><button class="b go" id="pall-${g}" data-do="partall" data-id="${g}">Approve the ${of(g).filter(partWaits).length} parts above that still wait</button></div>` : ''}</div>` : '';
  $('parts').innerHTML = block('open', 'Choices for you', 'Each one comes with a recommendation.') + block('shape', 'How it works', '') + block('steps', 'Order of work', 'Each step can stop the project before the next one costs anything.');
}
// ---------- decisions and build notes: cards with room for a comment ----------
const COLS = { review: ['decided', 'why', 'other', 'affects', 'revised'], notes: ['built', 'checked', 'not_checked', 'look_at', 'changed'] };
const cards = c => list(S[c]).filter(x => x.side === ui.tab && !x.removed);
const cardText = x => sha(JSON.stringify(['title', ...COLS.review, ...COLS.notes].map(k => x[k] || ''))).slice(0, 16);
const seen = x => x.ok?.text === cardText(x), cardWaits = x => !x.removed && !seen(x) && !x.comment;
const LABEL = { decided: 'Decided', why: 'Why', other: 'The other ways', affects: 'What it affects', revised: 'Changed since', built: 'What was built', checked: 'What was checked', not_checked: 'Not tried yet', look_at: 'Look at this first', changed: 'How the ontology changed' };
const CARDSTATE = { decided: 'Decided', revised: 'Changed while building', built: 'Built' };
function card(c, x) {
  const id = esc(x.id), key = `${c}/${x.id}`, text = ui.typed[key] ?? x.comment?.text ?? '';
  const rows = COLS[c].filter(k => x[k]).map(k => `<div class="r-${k}"><dt>${LABEL[k]}</dt><dd>${paras(x[k])}</dd></div>`).join('');
  const ents = (x.entries || []).filter(i => S.entries.has(i)), decs = (x.decisions || []).filter(i => S.review.has(i));
  return `<article class="card" id="${c}-${id}"><h4>${x.step ? `<span class="tag">Step ${esc(x.step)}</span>` : ''}${esc(x.title)}${CARDSTATE[x.state] ? `<span class="tag">${CARDSTATE[x.state]}</span>` : ''}</h4><dl>${rows}</dl>
    ${ents.length ? `<details class="wrote"><summary>${n(ents.length, 'entry', 'entries')} it touches</summary>${links(ents)}</details>` : ''}${decs.length ? `<p class="small">${decs.map(i => `<button class="link" data-do="todecision" data-id="${esc(i)}">${esc(S.review.get(i).title)}</button>`).join('')}</p>` : ''}
    <label for="c-${c}-${id}">Your comment<textarea id="c-${c}-${id}" data-c="${esc(key)}" rows="2" placeholder="What you would do differently, or a question">${esc(text)}</textarea></label>
    <div class="acts"><button class="b" id="cs-${c}-${id}" data-do="comment" data-id="${esc(key)}">Save the comment</button>${seen(x) ? `<span class="okd">Fine with you, ${day(x.ok.on)}</span>` : `<button class="b go" id="ck-${c}-${id}" data-do="fine" data-id="${esc(key)}">${c === 'review' ? 'Fine with me' : 'I have read it'}</button>`}${x.ok && !seen(x) ? '<span class="okd">Changed since you looked</span>' : ''}${x.comment ? `<span class="okd">Comment saved ${day(x.comment.at)}</span>` : ''}${x.by ? `<span class="small soft">By the ${esc(who(x.by))}</span>` : ''}</div></article>`;
}
function drawCards() {
  for (const [c, sec, none] of [['review', 'review', 'No decisions yet. What a chat decides in your stead will stand here for you to look over.'], ['notes', 'notes', 'No build notes yet. There will be one for each step that is built.']]) {
    $(sec).hidden = page() !== (c === 'review' ? 'decisions' : 'notes');
    const xs = cards(c), m = S.meta.get(`${c}-${ui.tab}`), groups = [...new Set(xs.map(x => x.group || ''))];
    $(sec + 'lead').textContent = m?.lead || (xs.length ? '' : none);
    $(sec + 'date').textContent = m?.on ? `As of ${day(m.on)}` : '';
    $(sec + 'list').innerHTML = groups.map(g => { const of = xs.filter(x => (x.group || '') === g), left = of.filter(cardWaits).length; return `<div class="pg">${g ? `<h3>${esc(g)}</h3>` : ''}<div class="cards">${of.map(x => card(c, x)).join('')}</div></div>`; }).join('');
  }
}
const clip = x => { const { id: _, ...rest } = x; return rest; };
const parse = key => { const i = key.indexOf('/'); return [key.slice(0, i), key.slice(i + 1)]; };
async function saveComment(key, fine) {
  const [c, id] = parse(key), x = S[c].get(id); if (!x) return;
  const text = (ui.typed[key] ?? x.comment?.text ?? '').trim(), doc = clip(x);
  if (text) doc.comment = x.comment?.text === text ? x.comment : { text, at: new Date().toISOString() }; else delete doc.comment;
  if (fine) doc.ok = { by: 'owner', on: today(), text: cardText(x) };
  if (await write([[c, id, doc]], fine ? 'Noted.' : text ? 'Comment saved.' : 'Comment taken away.')) { delete ui.typed[key]; keep(); }
}
function openPart(id, focus, was) {
  const p = S.plan.get(id); if (!p) return;
  ui.part = was || ui.kept['plan/' + id] || { id, title: p.title, text: p.text, remark: p.remark?.text || '', from: partText(p) };
  for (const k of ['title', 'text', 'remark']) $('p-f-' + k).value = ui.part[k];
  $('pword').textContent = p.group === 'open' ? 'Your answer' : 'Your remark to the command center';
  $('pnote').textContent = ui.part.from !== partText(p) ? 'This part changed while you had it open. Saving replaces the new text.' : '';
  if (!$('pdlg').open) $('pdlg').showModal();
  $(focus || 'p-f-text').focus();
}
const partDoc = (p, f, yes) => {
  const doc = { ...p, ...f }, moved = doc.title !== p.title || doc.text !== p.text;
  if (moved) { doc.history = [...(p.history || []), { at: today(), title: p.title, text: p.text }].slice(-8); doc.changed = { by: 'owner', at: new Date().toISOString() }; }
  if (yes || (moved && !p.remark)) doc.approval = { by: 'owner', on: today(), text: partText(doc) };
  for (const k of Object.keys(doc)) if (empty(doc[k])) delete doc[k];
  const { id: _, ...rest } = doc; return rest;
};
async function savePart() {
  const f = ui.part, p = S.plan.get(f.id), text = f.remark.trim();
  const remark = text ? (p.remark?.text === text ? p.remark : { text, at: new Date().toISOString() }) : null;
  if (await write([['plan', f.id, partDoc(p, { title: f.title.trim(), text: f.text.trim(), remark }, false)]], 'Saved.')) { delete ui.kept['plan/' + f.id]; ui.part = null; keep(); $('pdlg').close(); }
}
const redraw = () => { if (!queued) { queued = true; setTimeout(draw, 0); } };

// ---------- saving ----------
function toast(text, back) {
  $('tt').textContent = text; $('tu').hidden = !back; $('toast').hidden = false; undo = back || null;
  clearTimeout(timer); timer = setTimeout(() => { $('toast').hidden = true; undo = null; }, back ? 12000 : 7000);
}
const why = e => ({ quota_exceeded: 'the page is full.', invalid_argument: 'this view may not change the entries.', resource_exhausted: 'too many changes at once. Wait a moment and try again.' }[e?.code] || 'the page could not reach claude.ai. Try again.');
const clean = o => JSON.parse(JSON.stringify(o));
const path = (c, id) => db.doc(`${c}/${id}`);
// each write is [collection, id, the whole document or null to delete]
async function write(ops, said) {
  if (!db) { toast('Not saved: this view has no connection to the entries. Open the page signed in on claude.ai.'); return false; }
  const before = ops.map(([c, id]) => { const o = S[c].get(id); if (!o) return [c, id, null]; const { id: _, ...rest } = o; return [c, id, rest]; });
  const one = async ([c, id, d]) => { for (let i = 0; ; i++) try { return await (d ? path(c, id).set(clean(d)) : path(c, id).delete()); } catch (e) { if (i > 5 || !['resource_exhausted', 'unavailable'].includes(e?.code)) throw e; await new Promise(r => setTimeout(r, 800 * (i + 1))); } };
  const run = async list => { let k = 0; for (const x of list) { if (list.length > 4) toast(`Saving ${++k} of ${list.length}.`); await one(x); } };
  try { await run(ops); }
  catch (e) { toast('Not saved: ' + why(e)); return false; }
  toast(said, async () => { try { await run(before); toast('Undone.'); } catch (e) { toast('Not undone: ' + why(e)); } });
  return true;
}
// the entry's document after a change: the wording before it goes to the history
function next(e, fields, yes) {
  const old = wording(e), doc = { ...e, ...fields };
  for (const k of Object.keys(doc)) if (empty(doc[k])) delete doc[k];
  if (JSON.stringify(old) !== JSON.stringify(wording(doc))) {
    if (e.says) doc.history = [...(e.history || []), { at: today(), entry: old, ...(e.approval ? { approval: e.approval } : {}) }].slice(-12);
    doc.changed = { by: 'owner', at: new Date().toISOString() };
  }
  if (yes) doc.approval = { by: 'owner', on: today(), text: digest({ ...doc, id: e.id }) };
  const { id: _, ...rest } = doc;
  return rest;
}
const approveOps = es => es.map(e => ['entries', e.id, next(e, {}, true)]);

// ---------- the form ----------
const TEXT = ['says', 'value', 'min', 'max', 'known_from', 'where', 'version', 'example', 'note', 'remark'];
const prefix = area => { const e = every().find(x => x.area === area); return e ? e.id.split('.')[0] : area; };
const slug = s => s.toLowerCase().normalize('NFKD').replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
const formEntry = () => {
  const f = ui.form, e = { kind: f.kind, says: f.says, example: f.example, note: f.note, uses: f.uses, because: f.because };
  if (f.kind === 'setting') Object.assign(e, { value: f.value, min: f.min, max: f.max, unit: f.unit });
  if (f.kind === 'fact') Object.assign(e, { known_from: f.known_from, where: f.where, version: f.version });
  for (const k of Object.keys(e)) if (typeof e[k] === 'string') e[k] = e[k].replace(/\s+/g, ' ').trim();
  e.id = f.isNew ? `${prefix(f.area)}.${slug(f.name || '')}` : f.id;
  return e;
};
function openForm(form, focus) {
  ui.form = form;
  const f = form, d = $('dlg');
  for (const x of d.querySelectorAll('[data-new]')) x.hidden = !f.isNew;
  $('dtitle').textContent = f.isNew ? 'Add an entry' : `Change this ${KIND[f.kind].toLowerCase()}`;
  $('dsub').textContent = f.isNew ? 'One entry says one thing, in plain words.' : f.id;
  $('f-area').innerHTML = areasHere().map(a => `<option value="${esc(a.id)}">${esc(a.title || a.id)}</option>`).join('');
  $('f-unit').innerHTML = '<option value="">Nothing yet</option>' + units().map(u => `<option value="${esc(u.id)}">${esc(name(u))}</option>`).join('');
  $('f-kind').value = f.kind; $('f-area').value = f.area; $('f-unit').value = f.into || ''; $('f-name').value = f.name || ''; $('f-unit2').value = f.unit || '';
  for (const k of TEXT) $('f-' + k).value = f[k] || (k === 'known_from' ? 'read' : '');
  fresh();
  if (!d.open) d.showModal();
  $(focus || 'f-says').focus();
}
function fresh() {
  const f = ui.form;
  for (const x of $('dlg').querySelectorAll('[data-kinds]')) x.hidden = x.dataset.kinds !== f.kind;
  for (const k of ['uses', 'because']) {
    $('c-' + k).innerHTML = f[k].map(i => `<button type="button" class="chip" data-drop="${k}" data-id="${esc(i)}" aria-label="Take away: ${esc(i)}">${esc(i)} ×</button>`).join('');
    $('f-' + k).innerHTML = `<option value="">Add one</option>` + every().filter(e => e.id !== f.id && !f[k].includes(e.id) && (k === 'uses' || ['decision', 'fact'].includes(e.kind))).map(e => `<option value="${esc(e.id)}">${esc(e.id)}: ${esc(e.says.slice(0, 70))}</option>`).join('');
  }
  judge();
}
function judge() {
  const f = ui.form, e = formEntry(), bad = f.says.trim() || f.name ? wrong(e, S.entries, f.isNew) : [];
  const now = f.isNew ? null : S.entries.get(f.id), same = now && JSON.stringify(wording({ ...now, ...e, open: now.open })) === JSON.stringify(wording(now));
  if (now && f.from && f.from !== digest(now)) bad.unshift(`This entry changed while you had it open. It now says: "${now.says}" Saving replaces that.`);
  $('count').textContent = `${f.says.length} of ${LONGEST} characters`;
  $('wrong').innerHTML = bad.map(b => `<li>${esc(b)}</li>`).join('');
  const block = bad.filter(b => !b.startsWith('This entry changed'));
  $('s-yes').disabled = !!block.length || !f.says.trim() || !!now?.open || (same && approved(now));
  $('s-draft').disabled = !f.says.trim() || !/^[a-z0-9-]+\.[a-z0-9-]+$/.test(e.id) || (f.isNew && S.entries.has(e.id));
  $('s-draft').textContent = same ? 'Save the remark only' : 'Save, not approved yet';
}
function edit(id, focus) {
  const e = S.entries.get(id);
  if (!e) return;
  openForm(ui.kept[id] || { id, ...Object.fromEntries(TEXT.map(k => [k, k === 'remark' ? e.remark?.text || '' : e[k] || ''])), kind: e.kind, area: e.area, unit: e.unit || '', uses: [...(e.uses || [])], because: [...(e.because || [])], from: digest(e) }, focus);
}
async function saveForm(yes) {
  const f = ui.form, e = formEntry(), now = f.isNew ? { id: e.id, area: f.area } : S.entries.get(f.id);
  const text = f.remark.trim(), remark = text ? (now.remark?.text === text ? now.remark : { text, at: new Date().toISOString() }) : null;
  const ops = [['entries', e.id, next(now, { ...Object.fromEntries(['example', 'note', 'uses', 'because', 'value', 'min', 'max', 'unit', 'known_from', 'where', 'version'].map(k => [k, null])), ...e, remark }, yes)]];
  if (f.isNew && f.into) { const { id: _, ...u } = S.units.get(f.into); ops.push(['units', f.into, { ...u, entries: [...u.entries, e.id] }]); }
  $('s-yes').disabled = $('s-draft').disabled = true;
  if (await write(ops, f.isNew ? 'Added.' : yes ? 'Saved and approved.' : 'Saved.')) {
    delete ui.kept[f.isNew ? '+' : f.id]; ui.form = null; keep(); $('dlg').close();
    if (f.isNew) jump(e.id);
  } else judge();
}
function jump(id) {
  if (sides.has(id) && !here({ id })) setTab(sides.get(id)[0]);
  setSub('rules');
  ui.open = id; ui.q = ''; ui.kind = ''; $('q').value = ''; $('kind').value = '';
  draw(); $('e-' + id)?.scrollIntoView({ block: 'center' });
}
// unsaved words outlive a reload on this device
const state = () => ({ tab: ui.tab, subs: ui.subs, typed: ui.typed, part: ui.part, open: ui.open, q: ui.q, kind: ui.kind, form: ui.form, kept: ui.kept, groups: ui.groups });
const keep = () => { try { localStorage.setItem('onto-draft', JSON.stringify({ form: ui.form, kept: ui.kept, part: ui.part, tab: ui.tab, subs: ui.subs, typed: ui.typed })); } catch { } };

// ---------- events ----------
function setTab(t) { if (!TABS[t] || t === ui.tab) return; Object.assign(ui, { tab: t, open: null, groups: null, q: '', kind: '' }); $('q').value = $('kind').value = ''; keep(); address(); }
const address = () => { try { history.replaceState(null, '', '#' + (page() === first(ui.tab) ? ui.tab : ui.tab + '-' + page())); } catch { } };
const setSub = k => { if (PAGES[ui.tab][k] && k !== page()) { ui.subs = { ...ui.subs, [ui.tab]: k }; keep(); address(); } };
const byHash = () => { const [t, k] = location.hash.slice(1).split('-'); if (!TABS[t]) return false; setTab(t); setSub(PAGES[t][k] ? k : first(t)); return true; };
const DO = {
  tab: id => { setTab(id); draw(); }, sub: id => { setSub(id); draw(); }, comment: key => saveComment(key, false), fine: key => saveComment(key, true),
  todecision: id => { setSub('decisions'); draw(); $('review-' + id)?.scrollIntoView({ block: 'start' }); }, go: id => $(id)?.scrollIntoView({ behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth' }),
  partok: id => write([['plan', id, partDoc(S.plan.get(id), { remark: null }, true)]], 'Approved.'),
  partall: g => { const ps = planHere().filter(p => p.group === g && partWaits(p)); write(ps.map(p => ['plan', p.id, partDoc(p, {}, true)]), `Approved ${ps.length}.`); },
  partremark: id => openPart(id, 'p-f-remark'), partedit: id => openPart(id, 'p-f-text'), partsave: () => savePart(), partshut: () => shutPart(),
  open: id => { ui.open = ui.open === id ? null : id; draw(); },
  jump, edit, remark: id => edit(id, 'f-remark'),
  new: () => openForm(ui.kept['+'] || { isNew: true, kind: 'rule', area: areasHere()[0]?.id || 'general', name: '', into: '', says: '', example: '', note: '', remark: '', value: '', min: '', max: '', unit: '', known_from: 'read', where: '', version: '', uses: [], because: [] }, 'f-name'),
  approve: id => { const e = S.entries.get(id), bad = wrong(e, S.entries); bad.length ? (edit(id), toast('Settle what the form shows in red first.')) : write(approveOps([e]), 'Approved.'); },
  group: id => { ui.groups = ui.groups.includes(id) ? ui.groups.filter(g => g !== id) : [...ui.groups, id]; drawAsks(); $('g-' + id)?.focus({ preventScroll: true }); },
  approveall: (id, every) => { const es = live().filter(e => forYou(e) && !e.clash && e.area === id && (easy(e) || (every && empty(e.open) && !wrong(e, S.entries).length))); write(approveOps(es), `Approved ${es.length}.`); },
  remove: id => { const k = usedBy(id).length, { id: _, ...e } = S.entries.get(id); write([['entries', id, { ...e, removed: today() }]], 'Removed.' + (k ? ` ${n(k, 'entry still leans', 'entries still lean')} on it.` : '')); },
  restore: id => { const { id: _, removed, ...e } = S.entries.get(id); write([['entries', id, e]], 'Put back.'); },
  putback: (id, i) => { const e = S.entries.get(id), h = e.history[i], doc = next(e, { ...Object.fromEntries(Object.keys(wording(e)).map(k => [k, null])), ...h.entry }, false); if (h.approval && h.approval.text === digest({ ...doc, id })) doc.approval = h.approval; write([['entries', id, doc]], 'The earlier wording is back.'); }
};
document.addEventListener('click', ev => {
  const b = ev.target.closest('[data-do]'), c = ev.target.closest('[data-drop]');
  if (b) DO[b.dataset.do](b.dataset.id, +b.dataset.i);
  if (c) { const f = ui.form, k = c.dataset.drop; f[k] = f[k].filter(i => i !== c.dataset.id); fresh(); keep(); }
});
$('f').addEventListener('input', ev => {
  const f = ui.form, k = ev.target.id.slice(2), v = ev.target.value;
  if (!f) return;
  if (k === 'uses' || k === 'because') { if (v) f[k] = [...f[k], v]; fresh(); }
  else { f[k === 'unit' ? 'into' : k === 'unit2' ? 'unit' : k] = v; k === 'kind' ? fresh() : judge(); }
  f.touched = true; keep();
});
$('f').addEventListener('submit', ev => ev.preventDefault());
const shutPart = () => { const f = ui.part, p = f && S.plan.get(f.id); if (f && p && (f.title !== p.title || f.text !== p.text || f.remark !== (p.remark?.text || ''))) { ui.kept['plan/' + f.id] = f; toast('Closed without saving. Your words are kept here and come back when you open it again.'); } ui.part = null; keep(); $('pdlg').close(); };
$('pf').addEventListener('input', ev => { if (ui.part) { ui.part[ev.target.id.slice(4)] = ev.target.value; keep(); } });
$('pf').addEventListener('submit', ev => ev.preventDefault());
$('pdlg').addEventListener('cancel', ev => { ev.preventDefault(); shutPart(); });
$('tabs').addEventListener('keydown', ev => { if (!['ArrowLeft', 'ArrowRight'].includes(ev.key)) return; const k = Object.keys(TABS), t = k[(k.indexOf(ui.tab) + (ev.key === 'ArrowRight' ? 1 : k.length - 1)) % k.length]; DO.tab(t); $('tab-' + t).focus(); });
window.addEventListener('hashchange', () => { if (byHash()) draw(); });
document.addEventListener('input', ev => { const k = ev.target.dataset?.c; if (k) { ui.typed[k] = ev.target.value; keep(); } });
$('s-yes').addEventListener('click', () => saveForm(true));
$('s-draft').addEventListener('click', () => saveForm(false));
const shut = () => { const f = ui.form; if (f?.touched) { ui.kept[f.isNew ? '+' : f.id] = f; toast('Closed without saving. Your words are kept here and come back when you open it again.'); } ui.form = null; keep(); $('dlg').close(); };
$('s-no').addEventListener('click', shut);
$('dlg').addEventListener('cancel', ev => { ev.preventDefault(); shut(); });
$('q').addEventListener('input', ev => { ui.q = ev.target.value; drawList(); });
$('kind').addEventListener('change', ev => { ui.kind = ev.target.value; drawList(); });
$('tu').addEventListener('click', () => { const u = undo; $('toast').hidden = true; undo = null; u?.(); });

// ---------- start ----------
async function start(was) {
  let saved = null;
  try { saved = JSON.parse(localStorage.getItem('onto-draft')); } catch { }
  Object.assign(ui, { kept: saved?.kept || {}, form: saved?.form || null, part: saved?.part || null, tab: TABS[saved?.tab] ? saved.tab : 'campaign', subs: { ...ui.subs, ...saved?.subs }, typed: saved?.typed || {} }, was && 'q' in was ? was : {});
  { const [t, k] = location.hash.slice(1).split('-'); if (TABS[t]) { ui.tab = t; ui.subs = { ...ui.subs, [t]: PAGES[t][k] ? k : first(t) }; } }
  $('q').value = ui.q; $('kind').value = ui.kind;
  const slow = setTimeout(() => { if (got.size < LIVE.length) $('lead').textContent = 'The entries have not come yet. The page keeps trying.'; }, 10000);
  db = await (window.claude?.use?.('db') ?? null);
  if (!db) { clearTimeout(slow); $('lead').textContent = "This view can't reach the entries. Open the page signed in on claude.ai."; return; }
  for (const c of LIVE) db.collection(c).limit(1000).onSnapshot(s => {
    raw[c] = new Map(s.docs.map(d => [d.id, { ...d.data(), id: d.id }])); got.add(c); merge();
    if (got.size === LIVE.length) {
      clearTimeout(slow); redraw();
      if (ui.form && !$('dlg').open) setTimeout(() => ui.form && !$('dlg').open && (ui.form.isNew || S.entries.has(ui.form.id)) && openForm(ui.form), 0);
      else if (ui.form) judge();
      if (ui.part && !$('pdlg').open) setTimeout(() => ui.part && !$('pdlg').open && openPart(ui.part.id, null, ui.part), 0);
    }
  }, () => { clearTimeout(slow); $('lead').textContent = 'The connection to the entries was lost. Load the page again to go on.'; });
}
window.claude?.hot?.snapshot?.(state);
window.claude?.hot?.ready ? window.claude.hot.ready(start) : start(window.claude?.hot?.data);
}
