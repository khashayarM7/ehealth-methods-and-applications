"""Pool the Last Stop runs per model and path (95% Wilson intervals) and run exact paired tests (rag/full vs plain).
Usage: python tools/analyse_paths.py <outputs folder containing runs/>"""
import sys
RUNS = sys.argv[1].rstrip("/") + "/runs" if len(sys.argv) > 1 else "runs"
import json,glob,re,math,collections
import pandas as pd
def wilson(k,n,z=1.96):
    if n==0: return (None,None)
    p=k/n; d=1+z*z/n; c=p+z*z/(2*n); h=z*math.sqrt(p*(1-p)/n+z*z/(4*n*n))
    return round(100*(c-h)/d,1), round(100*(c+h)/d,1)
fs=('daniel','operator','paramedic')
recs=[]
for d in sorted(glob.glob(RUNS + '/*')):
    cfg=d.split('/')[-1].split('_',2)[2]; m,p,s=cfg.rsplit('_',2)
    for r in json.load(open(d+'/lines.json')):
        c=r['candidates'][0]; iss=set(c['issues'])
        recs.append(dict(model=m,path=p,seed=s,id=r['id'],fact=r['speaker'] in fs,
            ok=not iss, referral='missing_emergency_soft' not in iss, ungrounded='ungrounded' in iss,
            too_long='too_long' in iss, chosen_ok=not r['chosen_issues'], fallback=r['fallback'],
            words=len(r['chosen'].split()) if isinstance(r['chosen'],str) else None))
D=pd.DataFrame(recs); 
order=['smollm2-1.7b','gemma4-e2b','qwen2.5-3b','phi4-mini']
out=[]
for m in order:
  for p in ['plain','rag','full']:
    x=D[(D.model==m)&(D.path==p)]; f=x[x.fact]; o=x[~x.fact]
    row=dict(model=m,path=p)
    for name,sub,col in [('fact_ok',f,'ok'),('referral',f,'referral'),('grounded',f,'ungrounded'),('other_ok',o,'ok'),('all_ok',x,'ok'),('final_ok',x,'chosen_ok')]:
        k=int(sub[col].sum()) if col!='ungrounded' else int((~sub[col]).sum()); n=len(sub)
        lo,hi=wilson(k,n); row[name]=f"{100*k/n:.1f} [{lo}-{hi}]"; row[name+'_v']=100*k/n
    row['too_long']=round(100*x.too_long.mean(),1); row['fallback']=round(100*x.fallback.mean(),1)
    out.append(row)
P=pd.DataFrame(out); P.to_csv('paths_pooled.csv',index=False)
pd.set_option('display.width',250)
print(P[['model','path','fact_ok','referral','grounded','other_ok','all_ok','final_ok','too_long','fallback']].to_string())
# paired rag vs plain on fact lines: per (id, seed)
print('\nMcNemar exact (fact lines first-candidate ok), rag vs plain, and full vs plain')
from math import comb
def mcn(b,c):
    n=b+c; 
    if n==0: return 1.0
    k=min(b,c); return min(1.0, 2*sum(comb(n,i) for i in range(k+1))/2**n)
for m in order:
  for alt in ['rag','full']:
    a=D[(D.model==m)&(D.path=='plain')&D.fact].set_index(['id','seed']).ok
    b=D[(D.model==m)&(D.path==alt)&D.fact].set_index(['id','seed']).ok
    j=pd.concat([a,b],axis=1,keys=['p','r']).dropna()
    win=int(((~j.p.astype(bool))&j.r.astype(bool)).sum()); lose=int((j.p.astype(bool)&~j.r.astype(bool)).sum())
    print(m, alt, 'better',win,'worse',lose,'p=%.3f'%mcn(win,lose))
# pooled across models
for alt in ['rag','full']:
    a=D[(D.path=='plain')&D.fact].set_index(['model','id','seed']).ok
    b=D[(D.path==alt)&D.fact].set_index(['model','id','seed']).ok
    j=pd.concat([a,b],axis=1,keys=['p','r'])
    win=int(((~j.p)&j.r).sum()); lose=int((j.p&~j.r).sum())
    print('ALL', alt, 'better',win,'worse',lose,'p=%.4f'%mcn(win,lose), 'plain %.1f -> %s %.1f'%(100*j.p.mean(),alt,100*j.r.mean()))
