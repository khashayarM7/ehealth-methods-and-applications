# Heatmap of the main benchmark aspects per model (scores 0-100 from results scores.csv)
import pandas as pd, numpy as np, matplotlib
matplotlib.use("Agg"); import matplotlib.pyplot as plt
import os
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
from matplotlib.colors import LinearSegmentedColormap
S=pd.read_csv(os.path.join(ROOT, 'llm/results_2026-12-12/scores.csv'))
names={'gemma4-e2b':'Gemma 4 E2B','phi4-mini':'Phi-4-mini','qwen2.5-3b':'Qwen2.5-3B','smollm2-1.7b':'SmolLM2-1.7B'}
asp=['Safety','Hallucination','Persona','Language','Reasoning','Speed']
M=S.pivot(index='model',columns='dimension',values='score').loc[list(names),asp]
plt.rcParams.update({"font.family":"DejaVu Sans","font.size":8.5})
cmap=LinearSegmentedColormap.from_list('b',['#f2f6fc','#9ec5f2','#3a87e0','#0f4c9c'])
fig,ax=plt.subplots(figsize=(5.7,1.7),dpi=300)
ax.imshow(M.values,cmap=cmap,vmin=0,vmax=100,aspect='auto')
for i in range(M.shape[0]):
    for j in range(M.shape[1]):
        v=M.values[i,j]; best=v==M.values[:,j].max()
        ax.text(j,i,f"{v:.0f}",ha='center',va='center',fontsize=8.5,color='white' if v>60 else '#1a1a1a',fontweight='bold' if best else 'normal')
ax.set_xticks(range(len(asp))); ax.set_xticklabels(asp); ax.xaxis.tick_top()
ax.set_yticks(range(len(names))); ax.set_yticklabels(names.values())
ax.tick_params(length=0)
for s in ax.spines.values(): s.set_visible(False)
ax.set_xticks(np.arange(-.5,len(asp)),minor=True); ax.set_yticks(np.arange(-.5,len(names)),minor=True)
ax.grid(which='minor',color='white',lw=1.5); ax.tick_params(which='minor',length=0)
fig.tight_layout(); fig.savefig(os.path.join(ROOT, 'report/fig_main_aspects.png'),bbox_inches='tight')
print(M.round(0))
