"""Export the CostLive prompts from Claude Code session logs into docs/ai-workflow/prompt-log.md and
render one HTML page per session (screenshots/prompts/*.png are headless-Chrome captures of those pages).
Usage: python3 tools/ai-log/export_prompt_log.py <html-output-dir>"""
import json,os,html,re,sys
BASE=os.path.expanduser('~/.claude/projects/-Users-alichaaraoui/')
REPO=os.path.expanduser('~/Downloads/revit-cost-live')
OUT=sys.argv[1]
SESS=[
 ('01','planning-and-architecture','6bb60de6-2366-4096-a7bb-a92e650b7601','Planning, use cases, architecture choice, specs, first build (M0–M7)'),
 ('02','audit-and-v2-build','3650e846-42fc-49e0-8e44-afd41d614945','Audit, v2 milestones in parallel (M9–M13), Azure→AWS, dashboard redesign'),
 ('03','run-the-plugin','b077591b-e3e9-4653-a68b-c7c8fcba55f9','Running the app'),
 ('04','run-the-app','51946178-f511-4c3e-ae2d-07d7dccf3d18','Running the app'),
 ('05','v3-market-and-data-plan','e7b92f41-f916-4127-8c78-7f6c404e76a2','v3 plan: market research, competitor, data governance, data sources'),
 ('06','rhino-connector-spec','d2ca4d99-10ee-4c46-bb44-d8cdac1a3a75','Rhino connector spec'),
 ('07','submission-session','../-Users-alichaaraoui-Downloads-PORTFOLIO/ae8275c2-2d12-4369-91b3-a320d4669ec2','Preparing this submission: prompt export, screenshots, CI fix, docs, Sonnet review'),
]
def text_of(c):
    if isinstance(c,str): return c
    if isinstance(c,list): return '\n'.join(x.get('text','') for x in c if isinstance(x,dict) and x.get('type')=='text')
    return ''
def clean_user(t):
    t=t.strip()
    if t.startswith('<bash-input>'):
        m=re.search(r'<bash-input>(.*?)</bash-input>',t,re.S); return '$ '+m.group(1).strip() if m else None
    if t.startswith('<command') or t.startswith('<local') or t.startswith('<task-notification') or t.startswith('<system'): return None
    return t
md=['# Prompt log\n','Every prompt typed into Claude Code while building CostLive, exported from the Claude Code session logs (`~/.claude/projects/*/<session>.jsonl`), in order, with the timestamp (UTC) and the first lines of the AI reply. Agent dispatches show the prompt the lead agent wrote for each sub-agent and the model it ran on. Rendered screenshots of the same pages are in [`/screenshots/prompts`](../../screenshots/prompts).\n',
    'Typos are kept as typed.\n']
allp=0
for num,slug,sid,title in SESS:
    f=BASE+sid+'.jsonl'
    ev=[]; pending=None; models={}
    sub={}
    sd=BASE+sid+'/subagents'
    if os.path.isdir(sd):
        for fn in os.listdir(sd):
            if fn.endswith('.jsonl'):
                ms=set()
                for l in open(os.path.join(sd,fn),errors='ignore'):
                    try:o=json.loads(l)
                    except:continue
                    if o.get('type')=='assistant': ms.add(o['message'].get('model'))
                    if o.get('type')=='user' and 'first' not in sub.get(fn,{}):
                        sub.setdefault(fn,{})['first']=text_of(o['message'].get('content'))[:120]
                sub.setdefault(fn,{})['models']=ms-{'<synthetic>',None}
    for line in open(f,errors='ignore'):
        try:o=json.loads(line)
        except:continue
        t=o.get('type')
        if o.get('isSidechain'): continue
        if t=='assistant':
            msg=o['message']; m=msg.get('model')
            if m and m!='<synthetic>': models[m]=models.get(m,0)+1
            for c in msg.get('content') or []:
                if not isinstance(c,dict): continue
                if c.get('type')=='text' and pending is not None and not pending.get('reply') and c['text'].strip():
                    pending['reply']=c['text'].strip()
                if c.get('type')=='tool_use' and c['name'] in ('Agent','Task'):
                    i=c['input']; pr=i.get('prompt','')
                    mdl=i.get('model') or ''
                    for v in sub.values():
                        if v.get('first') and pr[:60] in v['first'] or (v.get('first','')[:60] and v['first'][:60] in pr): mdl=mdl or ','.join(sorted(v['models']))
                    ev.append({'kind':'agent','ts':o.get('timestamp',''),'desc':i.get('description',''),'type':i.get('subagent_type') or 'general-purpose','model':mdl or 'claude-opus-5-5 (inherited)','prompt':pr})
        elif (t=='attachment' or o.get('attachment')) and (o.get('attachment') or {}).get('type')=='queued_command':
            u=re.sub(r'</?pasted_content[^>]*>','',o['attachment'].get('prompt','')).strip()
            if not u or u.startswith('<'): continue
            pending={'kind':'prompt','ts':o.get('timestamp',''),'text':'[pasted while the agent was working]\n'+u}
            ev.append(pending)
        elif t=='user' and not o.get('isMeta'):
            u=clean_user(text_of(o['message'].get('content')))
            if not u: continue
            pending={'kind':'prompt','ts':o.get('timestamp',''),'text':u}
            ev.append(pending)
    prompts=[e for e in ev if e['kind']=='prompt']; allp+=len(prompts)
    md.append(f'\n## Session {num}: {title}\n')
    md.append(f'Session `{os.path.basename(sid)[:8]}` · {prompts[0]["ts"][:10]} · {len(prompts)} prompts · models: '+', '.join(f'{k} ({v} turns)' for k,v in models.items())+'\n')
    h=[f'<h1>Session {num} · {html.escape(title)}</h1><p class=meta>Claude Code · session {os.path.basename(sid)[:8]} · {prompts[0]["ts"][:10]} · '+', '.join(models)+'</p>']
    for e in ev:
        if e['kind']=='prompt':
            body=e['text'] if len(e['text'])<2500 else e['text'][:2500]+' …[truncated]'
            md.append(f'\n**{e["ts"][:16].replace("T"," ")} · Ali:**\n\n'+'\n'.join('> '+l for l in body.splitlines())+'\n')
            r=(e.get('reply') or '').strip()
            rr=r[:500]+(' …' if len(r)>500 else '')
            if rr: md.append('\n*Claude:* '+rr.replace('\n',' ')+'\n')
            h.append(f'<div class=u><span class=t>{e["ts"][:16].replace("T"," ")} · Ali</span><pre>{html.escape(body[:1500])}</pre></div>')
            if rr: h.append(f'<div class=a><span class=t>Claude</span><pre>{html.escape(rr)}</pre></div>')
        else:
            p=e['prompt']; pp=p[:700]+(' …' if len(p)>700 else '')
            md.append(f'\n*Agent dispatched* · `{e["type"]}` · model `{e["model"]}` · **{e["desc"]}**\n\n```text\n{pp}\n```\n')
            h.append(f'<div class=g><span class=t>Sub-agent · {html.escape(e["type"])} · {html.escape(e["model"])} · {html.escape(e["desc"])}</span><pre>{html.escape(pp)}</pre></div>')
    css='body{font:14px -apple-system,Helvetica;background:#f6f5f2;color:#222;max-width:980px;margin:24px auto;padding:0 20px}h1{font-size:20px}.meta{color:#777}pre{white-space:pre-wrap;font:13px/1.45 ui-monospace,Menlo;margin:4px 0}.u,.a,.g{border-radius:8px;padding:10px 14px;margin:10px 0}.u{background:#fff;border:1px solid #ddd}.a{background:#eef1f6;margin-left:40px}.g{background:#fbf4e6;border:1px dashed #d8b46a;margin-left:40px}.t{font-size:11px;color:#888;text-transform:uppercase;letter-spacing:.04em}'
    open(f'{OUT}/{num}_{slug}.html','w').write(f'<!doctype html><meta charset=utf-8><style>{css}</style>'+''.join(h))
md.insert(3,f'\n**{allp} prompts across {len(SESS)} sessions**, including session 07, which prepared this submission.\n')
open(f'{REPO}/docs/ai-workflow/prompt-log.md','w').write('\n'.join(md))
print(allp)
