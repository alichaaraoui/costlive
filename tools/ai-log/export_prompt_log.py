"""Export the CostLive prompts from Claude Code session logs into docs/ai-workflow/prompt-log.md and render
one HTML page per session (screenshots/prompts/*.png are headless-Chrome captures of those pages).
Prompts are exported verbatim; annotations.py adds phase, technique and notes alongside them.
Usage: python3 tools/ai-log/export_prompt_log.py <html-output-dir>"""
import json, os, html, re, sys
sys.path.insert(0, os.path.dirname(__file__))
from annotations import ANN, PHASES, KEY_MOMENTS
OMIT = {f'S07-P{i:02d}' for i in range(4, 13)} | {'S07-P26', 'S07-P29'}  # off-topic for the project
LAST = {'07': 32}  # the log covers session 07 up to the submission push

BASE = os.path.expanduser('~/.claude/projects/-Users-alichaaraoui/')
REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT = sys.argv[1]
SESS = [
    ('01', 'planning-and-architecture', '6bb60de6-2366-4096-a7bb-a92e650b7601', 'Planning, use cases, architecture choice, specs, first build (M0–M7)'),
    ('02', 'audit-and-v2-build', '3650e846-42fc-49e0-8e44-afd41d614945', 'Audit, v2 milestones in parallel (M9–M13), Azure→AWS, dashboard redesign'),
    ('03', 'run-the-plugin', 'b077591b-e3e9-4653-a68b-c7c8fcba55f9', 'Running the app'),
    ('04', 'run-the-app', '51946178-f511-4c3e-ae2d-07d7dccf3d18', 'Running the app'),
    ('05', 'v3-market-and-data-plan', 'e7b92f41-f916-4127-8c78-7f6c404e76a2', 'v3 plan: market research, competitor, data governance, data sources'),
    ('06', 'rhino-connector-spec', 'd2ca4d99-10ee-4c46-bb44-d8cdac1a3a75', 'Rhino connector spec'),
    ('07', 'submission-session', '../-Users-alichaaraoui-Downloads-PORTFOLIO/ae8275c2-2d12-4369-91b3-a320d4669ec2', 'Submission prep, Rhino plug-in (M19), sample buildings, structural systems, New project, live Revit 2027 test, user guide'),
]

def text_of(c):
    if isinstance(c, str): return c
    if isinstance(c, list): return '\n'.join(x.get('text', '') for x in c if isinstance(x, dict) and x.get('type') == 'text')
    return ''

def clean_user(t):
    t = t.strip()
    if t.startswith('<bash-input>'):
        m = re.search(r'<bash-input>(.*?)</bash-input>', t, re.S)
        return '$ ' + m.group(1).strip() if m else None
    if t.startswith('<'): return None
    if t.startswith('[Request interrupted'): return None
    if t.startswith('This session is being continued from a previous conversation'): return None  # automatic context summary, not typed
    return t

def read_session(sid):
    ev, pending, models = [], None, {}
    sub = {}
    sd = BASE + sid + '/subagents'
    if os.path.isdir(sd):
        for fn in os.listdir(sd):
            if not fn.endswith('.jsonl'): continue
            ms, first = set(), None
            for l in open(os.path.join(sd, fn), errors='ignore'):
                try: o = json.loads(l)
                except Exception: continue
                if o.get('type') == 'assistant': ms.add(o['message'].get('model'))
                if o.get('type') == 'user' and first is None: first = text_of(o['message'].get('content'))
            sub[fn] = (first or '', ms - {'<synthetic>', None})
    for line in open(BASE + sid + '.jsonl', errors='ignore'):
        try: o = json.loads(line)
        except Exception: continue
        if o.get('isSidechain'): continue
        t = o.get('type')
        if t == 'assistant':
            msg = o['message']; m = msg.get('model')
            if m and m != '<synthetic>': models[m] = models.get(m, 0) + 1
            for c in msg.get('content') or []:
                if not isinstance(c, dict): continue
                if c.get('type') == 'text' and pending is not None and not pending.get('reply') and c['text'].strip():
                    pending['reply'] = c['text'].strip()
                if c.get('type') == 'tool_use' and c['name'] in ('Agent', 'Task'):
                    i = c['input']; pr = i.get('prompt', ''); mdl = i.get('model') or ''
                    for first, ms in sub.values():
                        if first[:80] and (first[:80] in pr or pr[:80] in first): mdl = ','.join(sorted(ms)) or mdl
                    ev.append({'kind': 'agent', 'desc': i.get('description', ''), 'type': i.get('subagent_type') or 'general-purpose',
                               'model': mdl or 'claude-opus-5-5 (inherited)', 'prompt': pr})
        elif (o.get('attachment') or {}).get('type') == 'queued_command':
            u = re.sub(r'</?pasted_content[^>]*>', '', o['attachment'].get('prompt', '')).strip()
            if not u or u.startswith('<'): continue
            pending = {'kind': 'prompt', 'ts': o.get('timestamp', ''), 'text': u, 'queued': True}; ev.append(pending)
        elif t == 'user' and not o.get('isMeta'):
            u = clean_user(text_of(o['message'].get('content')))
            if not u: continue
            pending = {'kind': 'prompt', 'ts': o.get('timestamp', ''), 'text': u}; ev.append(pending)
    return ev, models

CSS = ('body{font:14px -apple-system,Helvetica;background:#f6f5f2;color:#222;max-width:980px;margin:24px auto;padding:0 20px}'
       'h1{font-size:20px}.meta{color:#777}pre{white-space:pre-wrap;font:13px/1.45 ui-monospace,Menlo;margin:4px 0}'
       '.u,.a,.g{border-radius:8px;padding:10px 14px;margin:10px 0}.u{background:#fff;border:1px solid #ddd}'
       '.a{background:#eef1f6;margin-left:40px}.g{background:#fbf4e6;border:1px dashed #d8b46a;margin-left:40px}'
       '.t{font-size:11px;color:#888;text-transform:uppercase;letter-spacing:.04em}'
       '.tag{display:inline-block;font-size:11px;border:1px solid #ccc;border-radius:10px;padding:0 7px;margin-left:6px;color:#555;text-transform:none;letter-spacing:0}'
       '.n{font-size:12.5px;color:#555;border-left:3px solid #c9c9c9;padding-left:8px;margin-top:6px}')

all_rows, body, total, RENUM = [], [], 0, {}
for num, slug, sid, title in SESS:
    ev, models = read_session(sid)
    prompts = [e for e in ev if e['kind'] == 'prompt']; total += len(prompts)
    k = 0
    for e in prompts:
        k += 1; e['id'] = f'S{num}-P{k:02d}'
        e['ann'] = ANN.get(e['id'], ('', '', ''))
    kept, skip = [], False
    for e in ev:
        if e['kind'] == 'prompt': skip = e['id'] in OMIT or int(e['id'][5:]) > LAST.get(num, 999)
        if not skip: kept.append(e)
    ev = kept
    prompts = [e for e in ev if e['kind'] == 'prompt']; total -= k - len(prompts)
    for i, e in enumerate(prompts, 1):
        RENUM[e['id']] = f'S{num}-P{i:02d}'; e['id'] = RENUM[e['id']]
    all_rows.extend(prompts)
    body.append(f'\n## Session {num}: {title}\n')
    body.append(f'Session `{os.path.basename(sid)[:8]}` · {prompts[0]["ts"][:10]} · {len(prompts)} prompts · models: '
                + ', '.join(f'{m} ({c} turns)' for m, c in models.items()) + '\n')
    h = [f'<h1>Session {num} · {html.escape(title)}</h1><p class=meta>Claude Code · session {os.path.basename(sid)[:8]} · '
         f'{prompts[0]["ts"][:10]} · {", ".join(models)} · prompts verbatim; grey notes are annotations</p>']
    for e in ev:
        if e['kind'] == 'prompt':
            phase, tech, note = e['ann']
            txt = e['text'] if len(e['text']) < 2500 else e['text'][:2500] + ' …[truncated]'
            q = ' *(sent while the agent was working)*' if e.get('queued') else ''
            body.append(f'\n<a id="{e["id"].lower()}"></a>\n**{e["id"]}** · {e["ts"][:16].replace("T", " ")} · `{phase}` · `{tech}`{q}\n')
            body.append('\n'.join('> ' + l for l in txt.splitlines()) + '\n')
            if note: body.append(f'\n📝 {note}\n')
            r = (e.get('reply') or '').strip(); rr = r[:400] + (' …' if len(r) > 400 else '')
            if rr: body.append('\n*Claude:* ' + rr.replace('\n', ' ') + '\n')
            h.append(f'<div class=u><span class=t>{e["id"]} · {e["ts"][:16].replace("T", " ")} · Ali<span class=tag>{phase}</span><span class=tag>{tech}</span></span>'
                     f'<pre>{html.escape(txt[:1500])}</pre>' + (f'<div class=n>{html.escape(note)}</div>' if note else '') + '</div>')
            if rr: h.append(f'<div class=a><span class=t>Claude</span><pre>{html.escape(rr)}</pre></div>')
        else:
            body.append(f'\n**Sub-agent dispatched** · `{e["type"]}` · model `{e["model"]}` · **{e["desc"]}**\n\n'
                        f'<details><summary>Full brief written by the lead agent ({len(e["prompt"]):,} characters)</summary>\n\n```text\n{e["prompt"]}\n```\n\n</details>\n')
            pp = e['prompt'][:700] + (' …' if len(e['prompt']) > 700 else '')
            h.append(f'<div class=g><span class=t>Sub-agent · {html.escape(e["type"])} · {html.escape(e["model"])} · {html.escape(e["desc"])}</span><pre>{html.escape(pp)}</pre></div>')
    open(f'{OUT}/{num}_{slug}.html', 'w').write(f'<!doctype html><meta charset=utf-8><style>{CSS}</style>' + ''.join(h))

ids = {e['id']: e for e in all_rows}
head = ['# Prompt log\n',
        f'**{total} prompts across {len(SESS)} sessions**, exported **verbatim** from Claude Code\'s session logs (`~/.claude/projects/*/<session>.jsonl`) '
        'by [`tools/ai-log/export_prompt_log.py`](../../tools/ai-log/export_prompt_log.py). Typos are kept as typed. Screenshots of the same pages: '
        '[`/screenshots/prompts`](../../screenshots/prompts).\n',
        'Each prompt has an ID, its SDLC phase, the engineering move it makes (technique), and a 📝 note on what it was for and what it led to. '
        'The notes were written on 2026-12-06 from the session record ([`annotations.py`](../../tools/ai-log/annotations.py)); they explain the prompts and never change them. '
        '\n',
        '\n## Key moments: where I directed or corrected the AI\n', '| Prompts | What happened |', '|---|---|']
for a, b, what in KEY_MOMENTS:
    a, b = RENUM.get(a, a), RENUM.get(b, b) if b else b
    ref = f'[{a}](#{a.lower()})' + (f'–[{b}](#{b.lower()})' if b else '')
    head.append(f'| {ref} | {what} |')
head += ['\n## Prompts by SDLC phase\n', '| Phase | Prompts |', '|---|---|']
for ph in PHASES:
    lst = [e['id'] for e in all_rows if e['ann'][0] == ph]
    head.append(f'| {ph} ({len(lst)}) | ' + ', '.join(f'[{i}](#{i.lower()})' for i in lst) + ' |')
techs = {}
for e in all_rows:
    if e['ann'][1]: techs[e['ann'][1]] = techs.get(e['ann'][1], 0) + 1
head += ['\n**Techniques:** ' + ' · '.join(f'{t} {n}' for t, n in sorted(techs.items(), key=lambda x: -x[1])) +
         '. *Challenge* and *Correct* prompts question or reject AI output; *Gate* prompts stop the AI and require a plan, an audit or a test first.\n']
missing = [e['id'] for e in all_rows if not e['ann'][0]]
if missing: print('UNANNOTATED', missing)
open(f'{REPO}/docs/ai-workflow/prompt-log.md', 'w').write('\n'.join(head + body))
print(total, 'prompts')
