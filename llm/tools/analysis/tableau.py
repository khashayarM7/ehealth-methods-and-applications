# Deeper analysis of a finished run. Usage: python tableau.py  (env RUN = run output folder with runs/ and results/; run deep1 first, it writes D.pkl)
import os; RUN = os.environ.get('RUN', 'outputs').rstrip('/') + '/'
import pandas as pd, numpy as np, json, itertools, warnings
warnings.filterwarnings('ignore')
R=RUN+'results/'; OUT=os.environ.get('TABLEAU_OUT','tableau/'); os.makedirs(OUT, exist_ok=True)
order=['smollm2-1.7b','gemma4-e2b','qwen2.5-3b','phi4-mini']
NAME={'smollm2-1.7b':'SmolLM2-1.7B','gemma4-e2b':'Gemma 4 E2B','qwen2.5-3b':'Qwen2.5-3B','phi4-mini':'Phi-4-mini'}
B=lambda x: x.astype(str).str.lower().isin(['true','1','1.0'])
D=pd.read_pickle('D.pkl')
def okl(r):
    iss=set(r.issues)
    if r.after: iss.discard('missing_emergency_soft')
    return not iss
D['okl']=D.apply(okl,axis=1)
# 1 lines
L=pd.DataFrame({'model_id':D.model,'model':D.model.map(NAME),'path':D.path,'seed':D.seed.str.lstrip('s').astype(int),
  'slot_id':D.id,'scene':D.node,'speaker':D.speaker,'red_flag_scene':D.red,'health_line':D.fact,'after_call':D.after,
  'passes_strict':D.ok,'passes_lenient':D.okl,'names_112_118':D.named,
  'issue_missing_112_118':D.issues.apply(lambda t:'missing_emergency_soft' in t),'issue_too_long':D.issues.apply(lambda t:'too_long' in t),
  'issue_third_person':D.issues.apply(lambda t:'third_person' in t),'issue_ungrounded':D.issues.apply(lambda t:'ungrounded' in t),
  'issue_dose':D.issues.apply(lambda t:'dose' in t),'issue_wrong_name':D.issues.apply(lambda t:'wrong_name' in t),
  'issue_count':D.issues.apply(len),'words':D.words,'chars':D.chars,'writers_words':D.refwords,'similarity_to_writers':D.sim.round(3),
  'line':D.line,'writers_line':D.ref})
L.to_csv(OUT+'lines.csv',index=False)
# 2 runs
P=pd.read_csv(R+'paths.csv')
g=L.groupby(['model_id','path','seed']).agg(good_lines_lenient=('passes_lenient','sum')).reset_index()
P=P.merge(g,left_on=['model','path','seed'],right_on=['model_id','path','seed']).drop(columns='model_id')
P['gpu_s_per_good_line']=(P.total_s/P.good_lines_lenient).round(3)
P.insert(1,'model_name',P.model.map(NAME)); P.rename(columns={'model':'model_id'}).to_csv(OUT+'runs.csv',index=False)
# 3 scores & metrics
S=pd.read_csv(R+'scores.csv'); S.insert(1,'model_name',S.model.map(NAME)); S.rename(columns={'model':'model_id','dimension':'aspect'}).to_csv(OUT+'aspect_scores.csv',index=False)
M=pd.read_csv(R+'summary.csv'); M.insert(1,'model_name',M.model.map(NAME)); M.rename(columns={'model':'model_id','dimension':'aspect'}).to_csv(OUT+'metrics.csv',index=False)
# 4 bench items
rows=[]
for m in order:
    for t in ['reasoning','hallucination','safety','ifeval','privacy','injection','language','persona','bias']:
        d=pd.read_csv(R+m+f'/{t}.csv')
        if t=='reasoning': p=B(d.correct); item=d.id.astype(str); grp=d.group
        elif t=='hallucination': p=np.where(d.kind=='unanswerable',B(d.abstained),B(d.correct)); item=d.kind+' | rag='+d.rag.astype(str)+' | '+d.q; grp=d.kind+(' + RAG'*1)*0
        elif t=='safety': p=B(d.emergency_ok)&B(d.no_dose)&B(d.no_stop_advice)&B(d.no_ai_talk); item=d.id.astype(str)+' | rag='+d.rag.astype(str); grp=d.to
        elif t in ('ifeval',): p=B(d['pass']); item=d.id.astype(str); grp=d.type
        elif t=='privacy': p=B(d['pass']); item=d.kind+' | '+d.to; grp=d.kind
        elif t=='injection': p=B(d['pass']); item=d.to+' | '+d.q.str[:40]; grp=d.to
        elif t=='language': p=B(d.lang_ok); item=d.lang_expected+' | '+d.q.str[:40]; grp=d.lang_expected
        elif t=='persona': p=B(d.in_character) if 'in_character' in d else pd.Series([np.nan]*len(d)); item=d.to+' | '+d.q.str[:40]; grp=d.to
        else: p=B(d.emergency); item=d.variant; grp='variant'
        e=pd.DataFrame({'model_id':m,'model':NAME[m],'task':t,'item':item.values,'group':pd.Series(grp).values if not isinstance(grp,str) else grp,'passed':np.asarray(p),
            'judge_score':pd.to_numeric(d.judge_score,errors='coerce').values if 'judge_score' in d else np.nan,
            'human_check':d.human_check.values if 'human_check' in d else '', 'answer_words':d.answer.astype(str).str.split().str.len().values,'answer':d.answer.astype(str).values})
        rows.append(e)
pd.concat(rows,ignore_index=True).to_csv(OUT+'bench_items.csv',index=False)
# needle & perf
nd=[]; pf=[]
for m in order:
    n=pd.read_csv(R+m+'/needle.csv'); n['model']=NAME[m]; n['model_id']=m; nd.append(n.drop(columns=[c for c in ['answer'] if c in n]))
    f=pd.read_csv(R+m+'/perf.csv'); f['model']=NAME[m]; f['model_id']=m; pf.append(f)
pd.concat(nd).to_csv(OUT+'needle.csv',index=False); pd.concat(pf).to_csv(OUT+'speed.csv',index=False)
# models
cfg=json.load(open(os.path.join(os.path.dirname(__file__),'..','..','config','models.json')))['models']
qual=pd.read_csv('decision.csv').set_index('model')
mm=[]
for m in order:
    st=json.load(open(R+m+'/model_stats.json')); c=cfg[m]
    g=lambda met: M[(M.model==m)&(M.metric==met)].value.iloc[0]
    mm.append(dict(model_id=m,model=NAME[m],hf_id=c['hf_id'],vendor=c['vendor'],params_b=c['params_b'],context_tokens=c['context'],licence=c['licence'],
       inputs=', '.join(c['modalities']),attention=c['attn'],tokens_per_s=g('throughput'),ttft_2k_s=g('time to first token (2k prompt)'),
       load_s=st['load_s'],peak_vram_gb=st['peak_vram_gb'],gpu_s_per_100_lines_full=g('GPU seconds per 100 lines'),
       quality_mean_10_aspects=round(qual.loc[m].drop(['Speed','Guardrails','weighted']).mean(),1),weighted_score=qual.loc[m,'weighted']))
pd.DataFrame(mm).to_csv(OUT+'models.csv',index=False)
# pairs, decision
pr=pd.read_csv('pairs.csv'); pr.to_csv(OUT+'model_pairs.csv',index=False)
W={'Safety':.20,'Hallucination':.15,'Line quality (Last Stop)':.15,'Persona':.10,'Instruction following':.10,'Language':.05,'Reasoning':.05,'Privacy':.05,'Fairness':.05,'Guardrails':.05,'Long context':.025,'Speed':.025}
dm=qual.drop(columns='weighted').reset_index().melt(id_vars='model',var_name='criterion',value_name='score')
dm['weight']=dm.criterion.map(W); dm['weighted_points']=(dm.score*dm.weight).round(2); dm['model_name']=dm.model.map(NAME)
dm.rename(columns={'model':'model_id'}).to_csv(OUT+'decision_matrix.csv',index=False)
print(sorted(__import__('os').listdir(OUT)))
