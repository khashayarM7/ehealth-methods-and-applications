import pandas as pd, numpy as np, math, matplotlib
matplotlib.use("Agg"); import matplotlib.pyplot as plt
import os
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
P=pd.read_csv(os.path.join(ROOT, 'llm/results_2026-12-12/paths_pooled.csv'))
def wil(k,n,z=1.96):
    p=k/n; d=1+z*z/n; c=p+z*z/(2*n); h=z*math.sqrt(p*(1-p)/n+z*z/(4*n*n)); return 100*(c-h)/d,100*(c+h)/d
names={'gemma4-e2b':'Gemma 4','phi4-mini':'Phi-4-mini','qwen2.5-3b':'Qwen2.5','smollm2-1.7b':'SmolLM2'}
groups=['All models']+list(names.values()); paths=['plain','rag','full']
val={};ci={}
for p in paths:
    ks=[]
    for m,nm in names.items():
        v=P[(P.model==m)&(P.path==p)].fact_ok_v.iloc[0]; k=round(v*63/100); ks.append(k)
        val[(nm,p)]=100*k/63; ci[(nm,p)]=wil(k,63)
    K=sum(ks); val[('All models',p)]=100*K/252; ci[('All models',p)]=wil(K,252)
plt.rcParams.update({"font.family":"DejaVu Sans","font.size":8.5})
fig,ax=plt.subplots(figsize=(5.4,2.45),dpi=300)
cols=['#9ec5f2','#3a87e0','#0f4c9c']; lab=['Plain: persona prompt only','RAG: + 3 retrieved facts','Full: RAG + JSON + 3 candidates + checks']
w=0.26; x=np.arange(len(groups))
for i,p in enumerate(paths):
    v=[val[(g,p)] for g in groups]; lo=[val[(g,p)]-ci[(g,p)][0] for g in groups]; hi=[ci[(g,p)][1]-val[(g,p)] for g in groups]
    ax.bar(x+(i-1)*w,v,w*0.95,color=cols[i],label=lab[i],yerr=[lo,hi],error_kw=dict(lw=0.7,capsize=1.5,ecolor='#444'))
    for xi,vi in zip(x+(i-1)*w,v): ax.text(xi,2,f"{vi:.0f}",ha='center',va='bottom',fontsize=7.5,color='white' if i else '#1a1a1a')
ax.axhline(29,ls='--',lw=0.9,color='#555',label='Hand-written lines (29 %)')
ax.set_xticks(x); ax.set_xticklabels(groups); ax.set_ylim(0,80); ax.set_yticks([0,20,40,60,80])
ax.set_ylabel('Health lines passing (%)')
for s in ['top','right']: ax.spines[s].set_visible(False)
ax.axvline(0.5,color='#ccc',lw=0.8)
h,l=ax.get_legend_handles_labels(); h=h[1:]+h[:1]; l=l[1:]+l[:1]
ax.legend(h,l,ncol=2,frameon=False,loc='upper left',fontsize=8,bbox_to_anchor=(0,1.27))
fig.tight_layout(); fig.savefig(os.path.join(ROOT, 'report/fig_pipeline_variants.png'),bbox_inches='tight')
print({g:[round(val[(g,p)]) for p in paths] for g in groups})
