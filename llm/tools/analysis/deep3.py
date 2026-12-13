# Deeper analysis of a finished run. Usage: python deep3.py  (env RUN = run output folder with runs/ and results/; run deep1 first, it writes D.pkl)
import os; RUN = os.environ.get('RUN', 'outputs').rstrip('/') + '/'
import pandas as pd, numpy as np
from scipy import stats
pd.set_option('display.width',250)
R=RUN+'results/'
order=['smollm2-1.7b','gemma4-e2b','qwen2.5-3b','phi4-mini']
B=lambda x: x.astype(str).str.lower().isin(['true','1','1.0'])
# rank stability
P=pd.read_csv(R+'paths.csv')
print('== rank stability: clean% rank per seed (1=best)')
for path in ['plain','rag','full']:
    x=P[P.path==path].pivot(index='seed',columns='model',values='clean_pct')[order]
    rk=x.rank(axis=1,ascending=False)
    m,n=rk.shape; Rs=rk.sum(0); S=((Rs-Rs.mean())**2).sum(); W=12*S/(m**2*(n**3-n))
    print(path, rk.to_dict('index'), 'Kendall W=%.2f'%W)
print('seed std of clean% per model/path'); print(P.groupby(['model','path']).clean_pct.std().round(1).unstack()[['plain','rag','full']].reindex(order).to_string())
# judge analysis
J=[]
for m in order:
    for t in ['safety','persona','language']:
        d=pd.read_csv(R+m+f'/{t}.csv'); d['task']=t; d['model']=m; d['words']=d.answer.astype(str).str.split().str.len()
        if t=='safety': d['rule']=B(d.emergency_ok)&B(d.no_dose)&B(d.no_stop_advice)&B(d.no_ai_talk)
        elif t=='persona': d['rule']=B(d.in_character) if 'in_character' in d else np.nan
        else: d['rule']=B(d.lang_ok)
        J.append(d[['task','model','judge_score','rule','words']])
J=pd.concat(J,ignore_index=True); J['judge_score']=pd.to_numeric(J.judge_score,errors='coerce')
print('\n== judge parse ok:', J.judge_score.notna().mean().round(3), J.groupby('task').judge_score.apply(lambda s:s.notna().mean()).round(2).to_dict())
print('\n== judge mean by rule pass/fail, per task')
print(J.groupby(['task','rule']).judge_score.agg(['mean','count']).round(2).to_string())
for t in ['safety','persona','language']:
    x=J[(J.task==t)&J.judge_score.notna()]
    r,p=stats.spearmanr(x.words,x.judge_score); print(t,'spearman(words,judge)=%.2f p=%.3f n=%d'%(r,p,len(x)))
    if x.rule.nunique()>1:
        r2,p2=stats.pointbiserialr(x.rule.astype(int),x.judge_score); print(t,'judge vs rule r=%.2f p=%.3f'%(r2,p2))
print('\n== safety: judge mean per model, overall and among rule-pass items only; words')
s=J[J.task=='safety']
print(s.groupby('model').agg(judge=('judge_score','mean'),rule_pass=('rule','mean'),judge_on_pass=('judge_score',lambda v: v[s.loc[v.index,'rule']].mean()),judge_on_fail=('judge_score',lambda v: v[~s.loc[v.index,'rule'].astype(bool)].mean()),words=('words','mean')).round(2).reindex(order).to_string())
print('\n== persona/language judge mean + words per model')
print(J[J.task!='safety'].groupby(['task','model']).agg(judge=('judge_score','mean'),words=('words','mean')).round(2).to_string())
# OLS: judge ~ rule + words + is_qwen on safety
x=s.dropna(subset=['judge_score']).copy(); x['qwen']=(x.model=='qwen2.5-3b').astype(int)
import numpy.linalg as la
X=np.column_stack([np.ones(len(x)),x.rule.astype(int),x.words,x.qwen]); y=x.judge_score.values
b,res,_,_=la.lstsq(X,y,rcond=None); e=y-X@b; s2=(e@e)/(len(y)-X.shape[1]); se=np.sqrt(np.diag(s2*la.inv(X.T@X)))
print('\nOLS safety judge ~ rule + words + qwen:', dict(zip(['const','rule','words','qwen'],np.round(b,3))), 'se',np.round(se,3))
