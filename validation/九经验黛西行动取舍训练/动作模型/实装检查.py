"""Recompute every scored menu from the native state and verify the committed choice."""
from 决策18 import *
modeldir=m
from functools import lru_cache
RESUME='\n# NEXT PROCESS: normal continue, same native saved game\n'
def subst(t):
    assert re.fullmatch('A[0-9]+',t)
    return int(t[1:])-1
def parser(l,meta):
    assert not any(s in l for s in ('COMPANION_PACE_ERROR','COMPANION_ROUTE_ERROR','COMPANION_RECOVERY_ERROR','COMPANION_TOME_ERROR','COMPANION_EARLY_ERROR','COMPANION_VALUE_ERROR'))
    chosen={};trace={};markers={};recover={}
    lim=(meta.get('nativeContinuation') or {}).get('lastSeqEachInterruptedProcess',[])
    for part,ceiling in zip(l.split(RESUME),[*lim,None],strict=True):
        for j,t in actions(part).items():
            if ceiling is None or j<ceiling:chosen[j]=t
        for line in part.splitlines():
            bucket=trace if line.startswith('COMPANION_PACESCORE ')else markers if line.startswith('COMPANION_APPROACH phase=pacevalue ')else recover if line.startswith('COMPANION_APPROACH phase=routevalue ')else None
            if bucket is None:continue
            values=dict(z.split('=',1)for z in line.split()[1:] if '=' in z);i=int(values['seq'])
            if ceiling is not None and i>=ceiling:continue
            assert bucket.setdefault(i,values)==values
    return chosen,trace,markers,recover
@lru_cache(None)
def policy(mp):
    import runpy
    return read(mp),sha(mp),runpy.run_path(str(mp.parent/'决策18.py'))['choose']
def inspect(p,mp):
    model,digest,pick=policy(mp)
    meta=read(p.with_suffix('.json'));s=meta['seed']
    db,log=native(p);chosen,trace,markers,recover=parser(log,meta)
    out=[]
    with closing(db):
        assert set(trace)<=set(chosen),(p,set(trace)-set(chosen))
        for j,t in sorted(chosen.items()):
            if t['idx']is None or t['question']!='PlayerWindowChooseOne':continue
            blob=db.execute('select save from states where seq=?',(j,)).fetchone()[0]
            if j not in trace and b'c01109' not in blob:continue
            x=public(blob);event=trace.get(j)
            b=subst(event['base'])if event else t['idx']
            if j in recover:assert b==subst(recover[j]['pick']),(p.name,j,'recovery',b,recover[j])
            z=pick(model,x,b)
            assert (event is None)==(z is None),(p.name,j,'coverage',event,z,x['menu'])
            if z is None:continue
            assert event['hash']==digest and subst(event['pick'])==z['submitted']
            assert all(event[a]==z[a]for a in ['kind','gate','family']),(p.name,j,'choice',event,z)
            assert int(event['edge'])==z['edge'] and int(event['dir'])==z['dir']
            for k in ('x','slots','votes'):
                a=[int(i)for i in event[k].split(',')];v=z[k]
                assert a==v,(p.name,j,k,[(name,m,n)for name,m,n in zip(COLS,a,v)if m!=n],a,v)
            assert max(abs(float(i)-v)for i,v in zip(event['q'].split(','),z['q'],strict=True))<1e-8
            changed=z['submitted']!=b
            assert changed==(j in markers) and t['idx']==z['submitted'],(p.name,j,'submission',z,t)
            if changed:
                marker=markers[j]
                assert subst(marker['base'])==b and subst(marker['pick'])==t['idx'] and marker['kind']==z['kind']
            req,=db.execute('select payload_hash from requests where expected_seq=? and committed_seq=?',(j,j+1)).fetchone()
            assert req
            out.append(dict(z,seq=j,seed=s,round=x['round'],region=x['region'],actions=x['actions'],hp=x['health'],sanity=x['sanity'],
                         clues=x['clues'],cash=x['resources'],changed=changed,baseMenu=x['menu'][b],
                         chosen=t['chosen'],payload=req,overrodeRoute=changed and j in recover,learned=changed and z['edge']>=0))
    assert set(trace)=={x['seq']for x in out} and set(markers)=={x['seq']for x in out if x['changed']},p
    return out
def summary(events):
    changes=[t for t in events if t['changed']]
    scored=[t for t in events if t['family'] in ('hall','life')]
    return dict(games=len(set(t['seed']for t in events)),decisions=len(events),scored=len(scored),
        comparisons=sum(1 if t['family']=='hall' and t['slots'][0]<0 else 3 if t['family']=='hall' else
                        sum(t['slots'][j]>=0 for j in [1,2,3])+sum(t['slots'][3]>=0 and t['slots'][j]>=0 for j in [1,2]) for t in scored),
        submitted=len(changes),changedGames=len(set(t['seed']for t in changes)),byFamily=Counter(t['family']for t in events),
        changed=Counter(t['kind']for t in changes),gates=Counter(t['gate']for t in events),learned=sum(t['learned']for t in changes),
        overrode=sum(t['overrodeRoute']for t in changes))
def dev(arm,name):
    events=[];mp=d/'试版'/arm/'权重.json'
    for t in read(d/(arm+name+'核对.json')):
        p=d/t['file'];assert sha(p)==t['sha'] and t['source']=='Recorded'
        ev=inspect(p,mp)
        for z in ev:z.update(root=t['root'],outcome=t['ending'])
        events+=ev
    cnt=summary(events)
    save(d/(arm+name+'评分.json'),dict(events=events,summary=cnt))
    print(arm,name,cnt)
def published():
    source=read(nf/'两批合并-原生配对.json');evidence=read(nf/'配对核验.json')['caseEvidence']
    events=[];same=0
    for c in source['cases']:
        s=c['seed'];a=evidence[str(s)];diff=a['firstDifferences']['v17 → v18']
        z=nf/c['batch']/'v18/留出/v18/01002'/f'{s}.zip'
        assert sha(z)==c['groups']['v18']['auditInput']['archiveSha256'].upper()
        moves=inspect(z,modeldir/'权重.json')
        changes=[y['seq']for y in moves if y['changed']]
        assert sorted(changes)==sorted(a['phases']['v18']['pacevalue']['matchedSubmittedSeqs'])
        if diff['entireNativeStateSequenceSame']:
            assert not changes;same+=1
        else:assert diff.get('modelOriginalIdVerified') and changes and min(changes)==diff['right']['seq'],(s,diff['kind'])
        for t in moves:
            first=t['changed'] and t['seq']==min(changes)
            t.update(first=first,batch=c['batch'],oldEnd=c['groups']['v17']['category'],newEnd=c['groups']['v18']['category'])
            if first:
                assert t['base']==subst(diff['left']['optionId']) and t['submitted']==subst(diff['right']['optionId'])
                t['original']=diff['left']['text']
        events+=moves
    n=summary(events);n['unchanged']=same
    assert n['changedGames']+same==len(source['cases'])==96
    save(nf/'实装复算.json',dict(events=events,summary=n));print(n)
if __name__=='__main__':published() if sys.argv[1]=='published' else dev(*sys.argv[1:])

