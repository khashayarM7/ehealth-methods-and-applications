# Deeper analysis of a finished run. Usage: python deep1.py  (env RUN = run output folder with runs/ and results/; run deep1 first, it writes D.pkl)
import os; RUN = os.environ.get('RUN', 'outputs').rstrip('/') + '/'
import json,glob,re,collections,math
import pandas as pd
pd.set_option('display.width',250); pd.set_option('display.max_columns',30)
E=re.compile(r"\b(112|118|ambulance|emergency)\b", re.I)
fs=('daniel','operator','paramedic')
AFTER={'v1_line-C0-R0','v1_daniel-C2-R0','v1_bp-C0-R0','v1_timed-L3','v1_timed-C2-R0','v1_timed-C3-R0','v1_para-L2','v1_para-C0-R0','v1_para-C1-R0','v1_para-C2-R0'}
recs=[];cands=[]
for d in sorted(glob.glob(RUN+'runs/*')):
    cfg=d.split('/')[-1].split('_',2)[2]; m,p,s=cfg.rsplit('_',2)
    for r in json.load(open(d+'/lines.json')):
        c=r['candidates'][0]
        recs.append(dict(model=m,path=p,seed=s,id=r['id'],node=r['node'],speaker=r['speaker'],red=r['red_flag'],fact=r['speaker'] in fs,
           issues=tuple(c['issues']),ok=not c['issues'],words=len(c['line'].split()),chars=len(c['line']),ref=r['reference'],
           refwords=len(r['reference'].split()),sim=r['similarity_to_reference'],line=c['line'],ts=c.get('total_s'),
           named=bool(E.search(c['line'])),after=r['id'] in AFTER))
        for cc in r['candidates']:
            for i in cc['issues']: cands.append(dict(model=m,path=p,issue=i))
D=pd.DataFrame(recs); D.to_pickle('D.pkl'); C=pd.DataFrame(cands)
order=['smollm2-1.7b','gemma4-e2b','qwen2.5-3b','phi4-mini']
print('== failure types: % of first lines with each issue, per model (all paths)')
for i in ['missing_emergency_soft','too_long','third_person','ungrounded','dose','wrong_name','ai_talk','empty']:
    D[i]=D.issues.apply(lambda t:i in t)
print((D.groupby(['model','path'])[['missing_emergency_soft','too_long','third_person','ungrounded','dose','wrong_name']].mean()*100).round(1).reindex(order,level=0).to_string())
print('\n== per speaker, full path, % clean first line')
print((D[D.path=='full'].pivot_table(index='speaker',columns='model',values='ok',aggfunc='mean')*100).round(0)[order].to_string())
print('\n== per speaker, plain path')
print((D[D.path=='plain'].pivot_table(index='speaker',columns='model',values='ok',aggfunc='mean')*100).round(0)[order].to_string())
print('\n== per node (scene), all models, % clean by path')
print((D.pivot_table(index='node',columns='path',values='ok',aggfunc='mean')*100).round(0)[['plain','rag','full']].to_string())
print('\n== red-flag vs normal lines, % clean (full)')
print((D[D.path=='full'].pivot_table(index='red',columns='model',values='ok',aggfunc='mean')*100).round(1)[order].to_string())
print('\n== red-flag vs normal, non-fact speakers only (full)')
x=D[(D.path=='full')&(~D.fact)]
print((x.pivot_table(index='red',columns='model',values='ok',aggfunc='mean')*100).round(1)[order].to_string())
# strict vs lenient referral
print('\n== referral strict (21 lines) vs lenient (11 before-call lines); also writers')
F=D[D.fact]
ref=F.drop_duplicates('id')
print('writers strict',round(100*ref.ref.str.contains(E).mean(),1),'lenient',round(100*ref[~ref.after].ref.str.contains(E).mean(),1), 'n before',(~ref.after).sum())
def okl(r):  # lenient: line ok if no issues except missing_emergency in an after-call slot
    iss=set(r.issues)
    if r.after: iss.discard('missing_emergency_soft')
    return not iss
F=F.assign(ok_len=F.apply(okl,axis=1))
t=F.groupby(['model','path']).agg(strict_named=('named','mean'),lenient_named=('named',lambda s: s[~F.loc[s.index,'after']].mean()),
   strict_ok=('ok','mean'),lenient_ok=('ok_len','mean'))
print((t*100).round(1).reindex(order,level=0).to_string())
tt=F.groupby('path').agg(strict_ok=('ok','mean'),lenient_ok=('ok_len','mean'),lenient_named=('named',lambda s: s[~F.loc[s.index,'after']].mean()))
print((tt*100).round(1).to_string())
print('\n== after-call lines that still name 112/118 (over-referral, harmless?)')
print((F[F.after].groupby(['model','path']).named.mean()*100).round(0).reindex(order,level=0).unstack().to_string())
