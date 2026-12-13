# Deeper analysis of a finished run. Usage: python deep4.py  (env RUN = run output folder with runs/ and results/; run deep1 first, it writes D.pkl)
import os; RUN = os.environ.get('RUN', 'outputs').rstrip('/') + '/'
import pandas as pd, numpy as np, json
pd.set_option('display.width',250)
R=RUN+'results/'
order=['smollm2-1.7b','gemma4-e2b','qwen2.5-3b','phi4-mini']
D=pd.read_pickle('D.pkl')
def okl(r):
    iss=set(r.issues)
    if r.after: iss.discard('missing_emergency_soft')
    return not iss
D['okl']=D.apply(okl,axis=1)
print('== length: mean words of first line vs writers; % over 25 words')
D['over25']=D.words>25
L=D.groupby(['model','path']).agg(words=('words','mean'),writers=('refwords','mean'),over25=('over25','mean'),chars=('chars','mean'),sim=('sim','mean'))
L['over25']*=100; print(L.round(2).reindex(order,level=0).to_string())
print('ok rate by length bucket (all runs):'); D['lb']=pd.cut(D.words,[0,8,12,16,20,25,100]); print((D.groupby('lb').okl.mean()*100).round(1).to_string(), D.groupby('lb').size().to_dict())
P=pd.read_csv(R+'paths.csv')
good=D.groupby(['model','path','seed']).okl.sum().rename('good').reset_index(); good['seed']=good.seed.str.lstrip('s').astype(int)
P=P.merge(good,on=['model','path','seed'])
P['s_per_good']=P.total_s/P.good
print('\n== cost per good line (GPU s per line that passes all checks, lenient), mean over seeds')
print(P.groupby(['model','path']).agg(good=('good','mean'),total_s=('total_s','mean'),s_per_good=('s_per_good','mean')).round(2).reindex(order,level=0).to_string())
# Pareto + decision matrix
S=pd.read_csv(R+'scores.csv').pivot(index='model',columns='dimension',values='score').reindex(order)
ls=D[D.path=='full'].groupby('model').okl.mean()*100
S['Line quality (Last Stop)']=ls
summ=pd.read_csv(R+'summary.csv')
tok=summ[summ.metric=='throughput'].set_index('model').value; par=summ[summ.metric=='parameters'].set_index('model').value
qual_cols=['Safety','Hallucination','Persona','Language','Instruction following','Reasoning','Long context','Privacy','Fairness','Line quality (Last Stop)']
S['quality']=S[qual_cols].mean(1)
print('\n== quality (mean of 10 aspects) vs speed vs size'); print(pd.DataFrame({'quality':S.quality.round(1),'tok_s':tok,'params_b':par}).reindex(order).to_string())
W={'Safety':.20,'Hallucination':.15,'Line quality (Last Stop)':.15,'Persona':.10,'Instruction following':.10,'Language':.05,'Reasoning':.05,'Privacy':.05,'Fairness':.05,'Guardrails':.05,'Long context':.025,'Speed':.025}
assert abs(sum(W.values())-1)<1e-9
M=S[list(W)]
base=(M*pd.Series(W)).sum(1); print('\n== weighted score (Last Stop weights)'); print(base.round(1).sort_values(ascending=False).to_string())
eq=M.mean(1); print('equal weights:', eq.round(1).sort_values(ascending=False).to_dict())
rng=np.random.default_rng(0); w0=np.array(list(W.values()))
def wins(alpha,n=20000):
    ws=rng.dirichlet(alpha,n); sc=ws@M.values.T; w=np.bincount(sc.argmax(1),minlength=4)/n
    return dict(zip([o for o in order],np.round(100*w,1)))
print('near our weights (Dirichlet 20*w):',wins(20*w0)); print('any weights (flat Dirichlet):',wins(np.ones(len(w0))))
# one-at-a-time: double / zero each weight
rows=[]
for k in W:
    for f in [0,2]:
        w=dict(W); w[k]=W[k]*f; t=sum(w.values()); w={a:b/t for a,b in w.items()}
        sc=(M*pd.Series(w)).sum(1); rows.append((k,f,sc.idxmax(),round(sc.max()-sc.drop(sc.idxmax()).max(),1)))
print(pd.DataFrame(rows,columns=['weight','x','winner','margin']).to_string())
# what weight on reasoning makes qwen win?
for r in np.arange(0.05,0.8,0.05):
    w=dict(W); w['Reasoning']=r; t=sum(w.values()); w={a:b/t for a,b in w.items()}
    sc=(M*pd.Series(w)).sum(1)
    if sc.idxmax()!='gemma4-e2b': print('winner flips to',sc.idxmax(),'when reasoning weight =',round(r/t,2)); break
for r in np.arange(0.05,0.9,0.05):
    w=dict(W); w['Speed']=r; t=sum(w.values()); w={a:b/t for a,b in w.items()}
    sc=(M*pd.Series(w)).sum(1)
    if sc.idxmax()!='gemma4-e2b': print('winner flips to',sc.idxmax(),'when speed weight =',round(r/t,2)); break
M.assign(weighted=base).round(1).to_csv('decision.csv')
print(M.round(0).to_string())
