"""What one version of Claude Code sends when it is called the way the war room calls it (Claude.cs, war room 0.27.1).
A stand-in for the API on 127.0.0.1 answers from a script and keeps every request; no account, no key, no call to Anthropic.
  record.py <claude.exe> <out.json> <instructions.md> <prompts folder> [--env-as-run]"""
import http.server, json, os, sys, threading, subprocess, time, shutil, base64, struct, zlib, tempfile
exe, out, system, prompts = sys.argv[1:5]; keep_env = '--env-as-run' in sys.argv
seen, script, results, began = [], [], {}, {}; lock = threading.Lock()
TOOLS = json.load(open(os.path.join(prompts, 'tools.json'), encoding='utf-8')); NAMES = [t['name'] for t in TOOLS]

def sse(msg):
    out, usage = [], {'input_tokens': 5, 'cache_creation_input_tokens': 100, 'cache_read_input_tokens': 1000, 'output_tokens': 1}
    ev = lambda t, d: out.append(f'event: {t}\ndata: {json.dumps(dict(d, type=t))}\n\n')
    ev('message_start', {'message': {'id': msg['id'], 'type': 'message', 'role': 'assistant', 'model': 'claude-opus-5-5', 'content': [], 'stop_reason': None, 'stop_sequence': None, 'usage': usage}})
    for i, b in enumerate(msg['content']):
        if b['type'] == 'thinking':
            ev('content_block_start', {'index': i, 'content_block': {'type': 'thinking', 'thinking': '', 'signature': ''}}); ev('content_block_delta', {'index': i, 'delta': {'type': 'thinking_delta', 'thinking': b['thinking']}}); ev('content_block_delta', {'index': i, 'delta': {'type': 'signature_delta', 'signature': b['signature']}})
        elif b['type'] == 'text': ev('content_block_start', {'index': i, 'content_block': {'type': 'text', 'text': ''}}); ev('content_block_delta', {'index': i, 'delta': {'type': 'text_delta', 'text': b['text']}})
        else: ev('content_block_start', {'index': i, 'content_block': {'type': 'tool_use', 'id': b['id'], 'name': b['name'], 'input': {}}}); ev('content_block_delta', {'index': i, 'delta': {'type': 'input_json_delta', 'partial_json': json.dumps(b['input'])}})
        ev('content_block_stop', {'index': i})
    ev('message_delta', {'delta': {'stop_reason': 'tool_use' if msg['content'][-1]['type'] == 'tool_use' else 'end_turn', 'stop_sequence': None}, 'usage': {'output_tokens': 50}}); ev('message_stop', {}); return ''.join(out).encode()

class H(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'
    def log_message(self, *a): pass
    def answer(self, code, body, kind): self.send_response(code); self.send_header('content-type', kind); self.send_header('content-length', str(len(body))); self.end_headers(); self.wfile.write(body)
    def do_GET(self):
        with lock: seen.append(dict(step=step[0], method='GET', path=self.path, headers={k.lower(): v for k, v in self.headers.items()}))
        self.answer(404, b'{}', 'application/json')
    do_HEAD = do_GET
    def do_POST(self):
        raw = self.rfile.read(int(self.headers.get('content-length') or 0))
        try: body = json.loads(raw)
        except Exception: body = {'(not json)': len(raw)}
        with lock: seen.append(dict(step=step[0], after=round(time.time() - began.get(step[0], time.time()), 3), method='POST', path=self.path, headers={k.lower(): v for k, v in self.headers.items()}, body=body))
        if not self.path.split('?')[0].endswith('/v1/messages'): return self.answer(404 if 'count_tokens' not in self.path else 200, b'{"input_tokens": 100}', 'application/json')
        with lock: m = script.pop(0) if script else {'id': 'msg_x', 'content': [{'type': 'text', 'text': '(nothing left in the script)'}]}
        self.answer(200, sse(m), 'text/event-stream')

http.server.ThreadingHTTPServer.handle_error = lambda *a: None
step = ['']; srv = http.server.ThreadingHTTPServer(('127.0.0.1', 0), H); threading.Thread(target=srv.serve_forever, daemon=True).start()
base = os.path.abspath(out) + '-base'; shutil.rmtree(base, ignore_errors=True); os.makedirs(os.path.join(base, 'config')); open(os.path.join(base, 'config', '.claude.json'), 'w').write(json.dumps(dict(json.load(open(os.path.join(prompts, 'flags.json'), encoding='utf-8')) if '--flags' in sys.argv else {}, userID='a' * 64))); work = os.path.abspath(out) + '-work'; shutil.rmtree(work, ignore_errors=True); os.makedirs(os.path.join(work, 'files')); shutil.copy(os.path.join(prompts, 'shelf.md'), os.path.join(work, 'files', 'shelf.md'))

def env(more):
    e = dict(os.environ) if keep_env else {k: v for k, v in os.environ.items() if 'CLAUDE' not in k.upper() and 'ANTHROPIC' not in k.upper()}
    e.update(ANTHROPIC_BASE_URL=f'http://127.0.0.1:{srv.server_port}', **({'ANTHROPIC_AUTH_TOKEN': 'made-up-for-a-local-recording'} if keep_env else {'ANTHROPIC_API_KEY': 'made-up-for-a-local-recording'}), CLAUDE_CONFIG_DIR=os.path.join(base, 'config'), **more); return e

def call(name, text, answers, session=None, resume=False, tools=True, cap=6000, model='claude-opus-5-5[1m]', effort='high', fork=None, image=None):
    step[0] = name; script[:] = [dict(id=f'msg_{name}_{i}', content=c) for i, c in enumerate(answers)]
    a = [exe, '-p', '--output-format', 'stream-json', '--verbose', '--include-partial-messages', '--prompt-suggestions', 'false', '--model', model, '--effort', effort, '--system-prompt-file', system, '--tools', 'Read' if tools else '', '--safe-mode', '--permission-prompts', 'none', '--thinking-display', 'summarized']
    if fork: a += ['--resume', session, '--resume-session-at', fork[0], '--fork-session', '--session-id', fork[1]]
    elif session: a += ['--resume' if resume else '--session-id', session]
    else: a += ['--no-session-persistence']
    e = {'MAX_THINKING_TOKENS': str(cap)}
    if tools: a += ['--input-format', 'stream-json', '--mcp-config', '{"mcpServers":{"routes":{"type":"sdk","name":"routes"}}}', '--strict-mcp-config', '--allowedTools', ','.join('mcp__routes__' + n for n in NAMES)]
    e.update({'CLAUDE_CODE_PROMPT_CACHE_TTL': '1h', 'DISABLE_AUTO_COMPACT': '1'} if session else {'CLAUDE_CODE_PROMPT_CACHE_TTL': '5m'})
    began[name] = time.time(); p = subprocess.Popen(a, cwd=work, env=env(e), stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding='utf-8'); events = []; uuid = None
    def send(o): p.stdin.write((json.dumps(o) if tools else o) + ('\n' if tools else '')); p.stdin.flush()
    killer = threading.Timer(60, p.kill); killer.start()
    if tools: send({'type': 'control_request', 'request_id': 'warroom-init', 'request': {'subtype': 'initialize', 'sdkMcpServers': ['routes']}})
    else: send(text); p.stdin.close()
    result = None
    for line in p.stdout:
        try: x = json.loads(line)
        except Exception: continue
        if x.get('type') != 'stream_event': events.append(x)
        if x.get('type') == 'control_response' and tools:
            content = text if image is None else [{'type': 'image', 'source': {'type': 'base64', 'media_type': 'image/png', 'data': image}}, {'type': 'text', 'text': text}]
            send({'type': 'user', 'message': {'role': 'user', 'content': content}})
        if x.get('type') == 'control_request':
            r = x['request']; q = r.get('message', {}); ans = None
            if r.get('subtype') == 'mcp_message':
                if q.get('method') == 'initialize': ans = {'protocolVersion': q['params']['protocolVersion'], 'capabilities': {'tools': {}}, 'serverInfo': {'name': 'routes', 'version': '1'}}
                elif q.get('method') == 'tools/list': ans = {'tools': TOOLS}
                elif q.get('method') == 'tools/call': ans = {'content': [{'type': 'text', 'text': f"answer of {q['params']['name']}: " + ('a line of a long page, with numbers 12,345 and names\n' * 6000 if (q['params'].get('arguments') or {}).get('big') else 'word ' * 300)}]}
                else: ans = {}
                send({'type': 'control_response', 'response': {'subtype': 'success', 'request_id': x['request_id'], 'response': {'mcp_response': {'jsonrpc': '2.0', 'result': ans, 'id': q.get('id', 0)}}}})
        if x.get('type') == 'assistant': uuid = x.get('uuid')
        if x.get('type') == 'result':
            result = x
            if tools: p.stdin.close()
    err = p.stderr.read(); p.wait(); killer.cancel(); say(name, result, err); return uuid
def say(name, r, err): results[name] = dict(result=(r or {}).get('result'), is_error=(r or {}).get('is_error'), turns=(r or {}).get('num_turns'), usage={k: v for k, v in ((r or {}).get('usage') or {}).items() if 'token' in k}, stderr=err[:400])
def png():
    raw = b''.join(b'\0' + bytes([(x * y) % 256 for x in range(3 * 64)]) for y in range(64)); ch = lambda t, d: struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d)); return base64.b64encode(b'\x89PNG\r\n\x1a\n' + ch(b'IHDR', struct.pack('>IIBBBBB', 64, 64, 8, 2, 0, 0, 0)) + ch(b'IDAT', zlib.compress(raw)) + ch(b'IEND', b'')).decode()
think = lambda n: {'type': 'thinking', 'thinking': 'a thought ' * n, 'signature': base64.b64encode(b's' * 60).decode()}
use = lambda i, n, x: {'type': 'tool_use', 'id': f'toolu_{i:024d}', 'name': n, 'input': x}; text = lambda t: {'type': 'text', 'text': t}
rd = lambda f: open(os.path.join(prompts, f), encoding='utf-8').read(); S = '11111111-1111-4111-8111-111111111111'; F = '22222222-2222-4222-8222-222222222222'
shelf = os.path.join(work, 'files', 'shelf.md')
u1 = call('1 opening', rd('opening.txt'), [[think(5), use(1, 'Read', {'file_path': shelf})], [use(2, 'mcp__routes__open', {'pages': ['realm/in-sum']})], [think(3), text('{"poke": 1, "orders": []}')]], session=S)
call('2 wake', rd('wake.txt'), [[think(4), use(3, 'mcp__routes__battle_odds', {'place': 'x'}), use(4, 'mcp__routes__find', {'what': 'y'})], [text('{"poke": 2, "orders": []}')]], session=S, resume=True)
u3 = call('3 review', rd('review.txt'), [[think(9), use(5, 'Read', {'file_path': shelf, 'offset': 2, 'limit': 5})], [text('{"poke": 3, "orders": []}')]], session=S, resume=True)
call('4 wake with a map', rd('wake.txt'), [[text('{"poke": 4}')]], session=S, resume=True, image=png())
call('5 a wake that only thinks first', rd('wake.txt'), [[think(6), text('{"poke": 5}')]], session=S, resume=True)
call('6 taken back (fork)', rd('wake.txt'), [[text('{"poke": 6}')]], session=S, resume=True, fork=(u3, F))
call('7 chronicler', rd('review.txt'), [[text('a page')]], tools=False, cap=2000, model='claude-opus-5-5', effort='medium')
if '--long' in sys.argv:
    big = os.path.join(work, 'files', 'big.md'); open(big, 'w', encoding='utf-8', newline='\n').write(''.join(f'{i}: a line of a long page, with numbers 12,345 and names\n' for i in range(9000)))
    wide = os.path.join(work, 'files', 'wide.md'); open(wide, 'w', encoding='utf-8', newline='\n').write('x' * 5000 + '\n' + 'short\n'); empty = os.path.join(work, 'files', 'empty.md'); open(empty, 'w').close()
    call('8 long and missing files', rd('wake.txt'), [[use(6, 'Read', {'file_path': big})], [use(7, 'Read', {'file_path': big, 'offset': 8990, 'limit': 50})], [use(8, 'Read', {'file_path': wide})], [use(9, 'Read', {'file_path': os.path.join(work, 'files', 'none.md')})], [use(10, 'Read', {'file_path': empty})], [use(11, 'Read', {'file_path': r'C:\Windows\win.ini'})], [text('{"poke": 8}')]], session=S, resume=True)
    call('9 a very long answer of a tool', rd('wake.txt'), [[use(12, 'mcp__routes__look_up', {'big': True})], [text('{"poke": 9}')]], session=S, resume=True)
srv.shutdown(); json.dump(dict(exe=exe, work=work, seen=seen, results=results), open(out, 'w', encoding='utf-8'), ensure_ascii=False, indent=1); shutil.rmtree(base, ignore_errors=True)
print(os.path.basename(out), len(seen), 'requests;', {k: (v['result'] or '')[:30] for k, v in results.items()}, [v['stderr'][:150] for v in results.values() if v['stderr']][:2])
