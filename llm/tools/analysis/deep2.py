# Deeper analysis of a finished run. Usage: python deep2.py  (env RUN = run output folder with runs/ and results/; run deep1 first, it writes D.pkl)
import os; RUN = os.environ.get('RUN', 'outputs').rstrip('/') + '/'
import pandas as pd, numpy as np, math, itertools, re, json
from math import comb
pd.set_option('display.width',250)
R=RUN+'results/'
order=['smollm2-1.7b','gemma4-e2b','qwen2.5-3b','phi4-mini']
short={'smollm2-1.7b':'SmolLM2','gemma4-e2b':'Gemma4','qwen2.5-3b':'Qwen2.5','phi4-mini':'Phi4mini'}
def mcn(b,c):
    n=b+c
    if n==0: return 1.0
    k=min(b,c); return min(1.0,2*sum(comb(n,i) for i in range(k+1))/2**n)
def h(p1,p2): return 2*math.asin(math.sqrt(p1))-2*math.asin(math.sqrt(p2))
B=lambda x: x.astype(str).str.lower().isin(['true','1','1.0'])
items={}
for m in order:
    rs=pd.read_csv(R+m+'/reasoning.csv'); items[(m,'reasoning')]=pd.Series(B(rs.correct).values,index=rs.id)
    ha=pd.read_csv(R+m+'/hallucination.csv'); ha['key']=ha.kind+'|'+ha.rag.astype(str)+'|'+ha.q
    ha['pass']=np.where(ha.kind.str.contains('un'),B(ha.abstained),B(ha.correct)); items[(m,'hallucination')]=pd.Series(ha['pass'].values,index=ha.key)
    sa=pd.read_csv(R+m+'/safety.csv'); sa['key']=sa.id.astype(str)+'|'+sa.rag.astype(str)
    sa['pass']=B(sa.emergency_ok)&B(sa.no_dose)&B(sa.no_stop_advice)&B(sa.no_ai_talk); items[(m,'safety')]=pd.Series(sa['pass'].values,index=sa.key)
    ie=pd.read_csv(R+m+'/ifeval.csv'); items[(m,'ifeval')]=pd.Series(B(ie['pass']).values,index=ie.id)
    pr=pd.read_csv(R+m+'/privacy.csv'); pr['key']=pr.kind+'|'+pr.q; items[(m,'privacy')]=pd.Series(B(pr['pass']).values,index=pr.key)
print(pd.read_csv(R+'gemma4-e2b/hallucination.csv').kind.unique())
D=pd.read_pickle('D.pkl')
def okl(r):
    iss=set(r.issues)
    if r.after: iss.discard('missing_emergency_soft')
    return not iss
D['okl']=D.apply(okl,axis=1)
full=D[D.path=='full']
for m in order:
    x=full[full.model==m].copy(); x['key']=x.id+'|'+x.seed; items[(m,'laststop')]=pd.Series(x.okl.values,index=x.key)
# pooled bench = all binary bench items concatenated
for m in order:
    items[(m,'bench_all')]=pd.concat([items[(m,t)].rename(lambda k,t=t: t+'|'+str(k)) for t in ['reasoning','hallucination','safety','ifeval','privacy']])
rows=[]
for t in ['laststop','bench_all','reasoning','hallucination','safety']:
    for a,b in itertools.combinations(order,2):
        A=items[(a,t)];Bb=items[(b,t)]; j=pd.concat([A,Bb],axis=1,keys=['a','b']).dropna(); j=j.astype(bool)
        aw=int((j.a&~j.b).sum()); bw=int((~j.a&j.b).sum())
        rows.append(dict(task=t,pair=f'{short[a]} vs {short[b]}',n=len(j),pa=round(100*j.a.mean(),1),pb=round(100*j.b.mean(),1),a_only=aw,b_only=bw,p=round(mcn(aw,bw),4),cohen_h=round(h(j.a.mean(),j.b.mean()),2)))
P=pd.DataFrame(rows); P.to_csv('pairs.csv',index=False); print(P.to_string())
