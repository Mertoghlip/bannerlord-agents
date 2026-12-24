// The page and onto.py must give an entry the same fingerprint, or approvals would be lost on the way: node ontology/page/test_logic.js
const { execFileSync } = require('child_process'), fs = require('fs'), os = require('os'), path = require('path');
const crypto = require('crypto'), Onto = require('./logic.js');
const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'onto-page-')), read = (...p) => JSON.parse(fs.readFileSync(path.join(folder, ...p), 'utf8'));
execFileSync('python', ['-B', path.join(__dirname, '..', 'onto.py'), 'page-out', folder, '--all']);
let bad = 0;
const test = (what, ok) => { console.log((ok ? '  pass: ' : '  FAIL: ') + what); bad += !ok; };
test('the hash is SHA-256', ['', 'abc', 'Gwígar "x" '.repeat(40)].every(t => Onto.sha(t) === crypto.createHash('sha256').update(t).digest('hex')));
const theirs = read('meta', 'project.json').entries, all = new Map(Object.keys(theirs).map(i => [i, { ...read('entries', i + '.json'), id: i }]));
const off = [...all.values()].filter(e => Onto.digest(e) !== theirs[e.id]).map(e => e.id);
test(`all ${all.size} entries have the same fingerprint in both${off.length ? ': not ' + off.join(', ') : ''}`, !off.length);
const unfit = [...all.values()].filter(e => Onto.wrong(e, all, false).length).map(e => e.id);
test(`the page finds nothing wrong with any of them${unfit.length ? ': but with ' + unfit.join(', ') : ''}`, !unfit.length);
process.exit(bad ? 1 : 0);
