"""Check native Recorded outcomes, archive identity, and complete same-save history."""
from 窗口 import *
import csv,sys
K='c01116'
def check(p,ref=None,seq=None,index=None):
    db,log=native(p)
    meta=read(p.with_suffix('.json'));q=actions(log)
    assert 'SOLO_QA_OVER' in log or ('DECK_SELECTED' in log and seq is None)
    assert not re.search(r'^COMPANION_(?:ERROR|TACTICS_UNAVAILABLE)|^QA_PRESS_MISS',log,re.M),p
    controls=[int(x) for x in re.findall('^QA_STEP choose:([0-9]+)',log,re.M)]
    assert controls==([] if index is None else [index]),(p,controls,index)
    out=dict(file=str(p.relative_to(here)) if p.is_relative_to(here) else p.name,sha=hashlib.sha256(p.read_bytes()).hexdigest().upper(),dll=meta.get('companion',meta.get('testedCompanion')),seed=meta['seed'],root=seq,forced=controls,verified={},tests=[],moves=[],hp=None,san=None,damage=0,first=None,exit=None,kill=None,appeared=None,trace=[l for l in log.splitlines() if l.startswith('COMPANION_APPROACH ')])
    if ref:
        source,srcLog=native(ref)
        with closing(source):
            for table,column in [('states','seq'),('requests','committed_seq'),('history_index','state_seq'),('undo_metadata','state_seq')]:
                sql=f'select * from {table} where {column}<=? order by rowid'
                a=source.execute(sql,(seq,)).fetchall()
                b=db.execute(sql,(seq,)).fetchall()
                assert a==b and len(a)>0,(table,p)
                out['verified'][table]=len(a)
            out['parentSha']=hashlib.sha256(ref.read_bytes()).hexdigest().upper()
            out['oldChoice']=actions(srcLog).get(seq)
            scene=point(source.execute('select save from states where seq=?',(seq,)).fetchone()[0])
            out['newSelection']=scene['menu'][index] if index is not None else None
            if index is not None:
                # A printed QA_STEP does not imply a successful submission.
                assert seq not in q, ('Autonomous AI took the specified first choice',p,seq)
                sql='select payload_hash from requests where expected_seq=? and committed_seq=?'
                def payload(db):
                    (value,),=db.execute(sql,(seq,seq+1)).fetchall()
                    return value
                if out['oldChoice'] is not None:
                    matches=out['oldChoice']['idx']==index
                    assert (payload(source)==payload(db))==matches,('Unexpected committed payload',p)
                    sql_next='select save from states where seq=?'
                    assert (source.execute(sql_next,(seq+1,)).fetchone()==db.execute(sql_next,(seq+1,)).fetchone())==matches,('Unexpected successor',p)
    seen=set()
    with closing(db):
        for i,blob in db.execute('select seq, save from states order by seq'):
            if seq is not None and i<seq:continue
            try:g,e,m,w=snap(blob)
            except KeyError as err:
                if err.args==('c01002',) and out['hp'] is None and seq is None:continue
                raise
            hp=m['health']-tok(m,'Damage');san=m['sanity']-tok(m,'Horror')
            if not out['exit']:out.update(hp=hp,san=san)
            if m['resigned'] or m['defeated']:
                out['exit']=out['exit'] or i
                out['ending']='撤' if m['resigned'] else '败'
            priest=next((a for a in e['enemies'].values() if a['cardCode']==K),None)
            dead=next((a['defeatedEnemyAttrs'] for a in g['gameMode']['That']['defeatedEnemies'].values() if a['defeatedEnemyAttrs']['cardCode']==K),None)
            if priest or dead:
                out['appeared']=out['appeared'] or i
                n=tok(dead or priest,'Damage')
                if n:out['first']=out['first'] or i
                out['damage']=max(out['damage'],n)
                if dead:out['kill']=out['kill'] or i
            t=g['gameSkillTest'];res=g['gameSkillTestResults']
            if t and res and t.get('result') and t['result']['tag']!='Unrun' and t['id'] not in seen and t.get('action') in ('Evade','Fight','Parley'):
                seen.add(t['id']);out['tests'].append([i,t['action'],priest is not None and priest['id']==t['target'].get('contents'),res['skillTestResultsSkillValue'],res['skillTestResultsIconValue'],res['skillTestResultsDifficulty'],[x['chaosTokenFace'] for x in t['resolvedChaosTokens']],res['skillTestResultsSuccess']])
            if i in q and (q[i]['question']=='PlayerWindowChooseOne' or q[i]['chosen'].startswith(('快速能力','换掉','结束选牌','投入'))):
                out['moves'].append([i,hp,san,m['remainingActions'],q[i]['chosen']])
        result=g['gameOutcome']
        assert result and result['source']=='Recorded',(p,result)
        if result['result']=='Won':
            assert out['kill'] and out['damage']>=5
            out['ending']='胜'
        assert out.get('ending') and (result['result']=='Won')==(out['ending']=='胜')
        out.update(last=i,source=result['source'],result=result['result'],round=g['gameRoundCount'])
    return out
def main():
    ap=argparse.ArgumentParser()
    ap.add_argument('--dir',type=Path,default=here)
    ap.add_argument('--csv',nargs='*',default=[])
    ap.add_argument('--full',action='store_true')
    ap.add_argument('--group',choices=['v7','v8','p1','p2','p3','p4','p5','b3','b4','v10','v11','v12'],default='v10')
    ap.add_argument('--store')
    a=ap.parse_args()
    main=here.parents[1]
    locations={'v7':main/'九经验黛西连续攻击训练/开发','v8':main/'九经验黛西行动余量训练/开发','b3':main/'九经验黛西法术收尾训练/开发/试版/b3','b4':main/'九经验黛西法术收尾训练/开发/试版/b4','v10':main/'九经验黛西解围训练/开发','v11':main/'九经验黛西攻撤训练/开发','v12':here}
    root=locations.get(a.group,here/'试版'/a.group)
    identity=read(root/'冻结记录.json')['sha256']
    files=[]
    if a.full:files.extend((p,None,None,None) for p in (a.dir/'完整开局'/a.group/'01002').glob('*.zip'))
    for name in a.csv:
        items=list(csv.DictReader((here/name).read_text(encoding='utf-8-sig').splitlines()))
        for x in items:
            s=int(x['seed']);i=int(x['seq'])
            f=a.dir/'同档'/f"{a.group}-{s}-{i}-{x['test']}.zip"
            if not f.exists():raise ValueError(str(f))
            parent=(here/x['parent']).resolve(strict=True)
            files.append((f,parent,i,int(x['option']) if x['option'] else None))
    result=[]
    for f,p,i,index in files:
        r=check(f,p,i,index)
        assert r['dll']==identity,(f,r['dll'],identity)
        if i is not None:assert r['seed']==int(f.stem.split('-')[1])
        r['file']=str(f.relative_to(a.dir))
        result.append(r)
        moves=';'.join(f"{n}{v.split(' · ')[-1][:9]}" for n,h,s,b,v in r['moves'] if i and n>i)[:58]
        print(f.stem,r['ending'],r['last'],f"{r['hp']}/{r['san']}",f"伤{r['damage']}",' '.join(f"{j}{t[0]}{a+b}/{d}{'+' if good else '-'}" for j,t,pr,a,b,d,tok,good in r['tests'] if (pr or t=='Parley'))[:65],moves)
    print(len(result),dict(collections.Counter(r['ending'] for r in result)))
    if a.store:(a.dir/a.store).write_text(json.dumps(result,ensure_ascii=False,indent=1),encoding='utf8')
if __name__=='__main__':main()

