// What the page and onto.py must agree on: an entry's meaning, its fingerprint, and what makes an entry unfit to approve. No page and no database in here, so that Node can test it.
const Onto = (() => {
  const FIELDS = ['id', 'kind', 'says', 'example', 'uses', 'because', 'value', 'min', 'max', 'unit', 'known_from', 'where', 'version', 'replaces', 'since', 'faults'];
  const LISTS = ['uses', 'because', 'faults'];
  const MINE = ['rule', 'decision'];
  const LONGEST = 250;
  const empty = v => v === undefined || v === null || v === '' || (Array.isArray(v) && !v.length);
  const pick = (e, keys) => { const o = {}; for (const k of keys) if (!empty(e[k])) o[k] = LISTS.includes(k) ? e[k].map(String) : String(e[k]); return o; };
  const meaning = e => pick(e, FIELDS);
  const wording = e => pick(e, [...FIELDS, 'open', 'note']);

  // SHA-256 of a text, as hex; the page may stand where the browser offers no crypto
  function sha(text) {
    const rot = (x, n) => (x >>> n) | (x << (32 - n)), k = [], h = [];
    for (let n = 2, p = []; k.length < 64; n++) if (p.every(q => n % q)) {
      p.push(n);
      if (h.length < 8) h.push(Math.floor((Math.sqrt(n) % 1) * 2 ** 32) | 0);
      k.push(Math.floor((Math.cbrt(n) % 1) * 2 ** 32) | 0);
    }
    const s = [...new TextEncoder().encode(text)], bits = s.length * 8;
    s.push(128);
    while (s.length % 64 !== 56) s.push(0);
    for (let i = 7; i >= 0; i--) s.push(Math.floor(bits / 2 ** (8 * i)) % 256);
    for (let b = 0; b < s.length; b += 64) {
      const w = [];
      for (let i = 0; i < 64; i++) w.push(i < 16 ? (s[b + 4 * i] << 24) | (s[b + 4 * i + 1] << 16) | (s[b + 4 * i + 2] << 8) | s[b + 4 * i + 3]
        : (w[i - 16] + (rot(w[i - 15], 7) ^ rot(w[i - 15], 18) ^ (w[i - 15] >>> 3)) + w[i - 7] + (rot(w[i - 2], 17) ^ rot(w[i - 2], 19) ^ (w[i - 2] >>> 10))) | 0);
      let [a, c, d, e, f, g, i2, j] = h;
      for (let i = 0; i < 64; i++) {
        const t1 = (j + (rot(f, 6) ^ rot(f, 11) ^ rot(f, 25)) + ((f & g) ^ (~f & i2)) + k[i] + w[i]) | 0;
        const t2 = ((rot(a, 2) ^ rot(a, 13) ^ rot(a, 22)) + ((a & c) ^ (a & d) ^ (c & d))) | 0;
        j = i2; i2 = g; g = f; f = (e + t1) | 0; e = d; d = c; c = a; a = (t1 + t2) | 0;
      }
      [a, c, d, e, f, g, i2, j].forEach((v, i) => { h[i] = (h[i] + v) | 0; });
    }
    return h.map(v => (v >>> 0).toString(16).padStart(8, '0')).join('');
  }

  // the same text Python's json.dumps(sort_keys=True, ensure_ascii=False) gives, so the same fingerprint
  function digest(e) {
    const m = meaning(e), one = v => Array.isArray(v) ? '[' + v.map(x => JSON.stringify(x)).join(', ') + ']' : JSON.stringify(v);
    return sha('{' + Object.keys(m).sort().map(k => JSON.stringify(k) + ': ' + one(m[k])).join(', ') + '}').slice(0, 16);
  }
  const approved = e => !!e.approval && e.approval.text === digest(e);

  const SMALL = new Set('the and that with for his are its not has was when they from than'.split(' '));
  const words = s => new Set((String(s).toLowerCase().match(/[a-z]{3,}/g) || []).filter(w => !SMALL.has(w)));

  // what stands in the way of approving this wording; all: Map of id to entry
  function wrong(e, all, isNew) {
    const out = [], says = String(e.says || ''), num = v => empty(v) ? null : Number(v);
    if (!/^[a-z0-9-]+\.[a-z0-9-]+$/.test(e.id || '')) out.push('Give it a short name.');
    else if (isNew && all.has(e.id)) out.push('That short name is taken in this area.');
    if (!says.trim()) out.push('Say something.');
    if (says.length > LONGEST) out.push(`It is ${says.length - LONGEST} characters too long. Shorten it, or make two entries of it.`);
    if (e.kind === 'rule' && /\d/.test(says)) out.push('A rule holds no number. Put the number in a setting and let the rule lean on it.');
    if (e.kind === 'setting') {
      const [v, lo, hi] = [num(e.value), num(e.min), num(e.max)];
      if (v === null) out.push('A setting needs a value.');
      else if ([v, lo, hi].some(x => x !== null && !Number.isFinite(x))) out.push('Value, lowest and highest must be numbers.');
      else if ((lo !== null && v < lo) || (hi !== null && v > hi)) out.push('The value is outside its own limits.');
    }
    if (e.kind === 'fact') for (const [k, n] of [['known_from', 'how it is known'], ['where', 'where it was found'], ['version', 'the game version']]) if (empty(e[k])) out.push(`A fact needs ${n}.`);
    for (const i of [...(e.uses || []), ...(e.because || [])]) if (!all.has(i) || all.get(i).removed) out.push(`It leans on ${i}, which is not there any more.`);
    const x = words(says);
    if (x.size >= 5) for (const o of all.values()) if (o.id !== e.id && !o.removed) {
      const y = words(o.says), both = [...x].filter(w => y.has(w)).length;
      if (y.size >= 5 && both >= 0.8 * new Set([...x, ...y]).size) out.push(`${o.id} says almost the same. Keep one of them.`);
    }
    return out;
  }

  // these entries and all they lean on
  function closure(ids, all) {
    const seen = new Set(), todo = [...ids];
    while (todo.length) { const i = todo.shift(), e = all.get(i); if (seen.has(i) || !e || e.removed) continue; seen.add(i); todo.push(...(e.uses || [])); }
    return [...seen].sort();
  }
  return { FIELDS, MINE, LONGEST, empty, meaning, wording, sha, digest, approved, wrong, closure };
})();
if (typeof module !== 'undefined') module.exports = Onto;
