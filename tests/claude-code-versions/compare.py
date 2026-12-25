"""Compares what two versions sent: every request of the scripted conversation, headers and body, path by path."""
import json,re,sys
def load(f):
    # only what must differ is taken out: the folder of the recording, the port, and the folder a picture is put in (named by a hash of the first)
    t=open(f,encoding='utf-8').read(); w=json.loads(t)['work']
    for x in (json.dumps(w)[1:-1],json.dumps(json.dumps(w)[1:-1])[1:-1],w.replace('\\','/')): t=t.replace(x,'WORK')
    t=re.sub(r'Temp((?:\\)+)claude((?:\\)+)[0-9a-f]{16}',r'Temp\1claude\2HASH',t); t=re.sub(r'127\.0\.0\.1:\d+','127.0.0.1:PORT',t); return json.loads(t)
def flat(v,p='',o=None):
    o={} if o is None else o
    if isinstance(v,dict): [flat(b,p+'/'+a,o) for a,b in v.items()]; o.setdefault(p+'{}',sorted(v)) if not v else None
    elif isinstance(v,list): o[p+'#']=len(v); [flat(b,f'{p}/{i}',o) for i,b in enumerate(v)]
    else: o[p]=v
    return o
A,B=load(sys.argv[1]),load(sys.argv[2]); full='--all' in sys.argv
a=[x for x in A['seen']]; b=[x for x in B['seen']]
print(sys.argv[1],'against',sys.argv[2]); print('requests',[(x['step'][:2],x['method'],x['path']) for x in a]==[(x['step'][:2],x['method'],x['path']) for x in b],len(a),len(b))
for s in sorted({x['step'] for x in a+b}):
    x,y=[q for q in a if q['step']==s],[q for q in b if q['step']==s]
    print('\n##',s,'|',len(x),'and',len(y),'requests')
    for i,(p,q) in enumerate(zip(x,y)):
        bp,bq=p.get('body',{}),q.get('body',{}); jp,jq=json.dumps(bp,ensure_ascii=False,sort_keys=True),json.dumps(bq,ensure_ascii=False,sort_keys=True)
        fp,fq=flat(bp),flat(bq); d=[k for k in sorted(set(fp)|set(fq)) if fp.get(k)!=fq.get(k)]
        hp={k:v for k,v in p['headers'].items()}; hq={k:v for k,v in q['headers'].items()}; hd=[k for k in sorted(set(hp)|set(hq)) if hp.get(k)!=hq.get(k)]
        print(f'  request {i+1} {p["path"]}: body {len(jp)} and {len(jq)} characters, {"IDENTICAL" if jp==jq else str(len(d))+" places differ"}; headers that differ: {hd}')
        for k in d[:12 if not full else 99]:
            u,v=str(fp.get(k)),str(fq.get(k)); n=next((j for j in range(min(len(u),len(v))) if u[j]!=v[j]),min(len(u),len(v))); print(f'     {k}: ...{u[max(0,n-60):n+140]!r}\n     {" "*len(k)}  ...{v[max(0,n-60):n+140]!r}')
        if i==0 or full:
            for k in hd: print(f'     header {k}: {str(hp.get(k))[:400]}\n     {" "*len(k)}         {str(hq.get(k))[:400]}')
