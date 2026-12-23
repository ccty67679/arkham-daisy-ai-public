"""Find independent examples when a risky heal can follow an investigation in the same turn."""
from 局面18 import *
def candidates():
    given=[(d/t['file'],t['seed'])for t in read(d/'v17定向复盘核对.json')if t['newSelection']=='01035']
    older=[(pd/u['path'],v['seed']) for v in read(prior/'动作模型/样本.json')if v['kind']=='heal' for u in v['choices'] if u and u['code']=='01035']
    source=[(d/t['parent'],t['seed'])for t in read(d/'首步清单.json')if t['kind']=='hall' and t['arm'] in ('v16','v17')]
    seen=set()
    for p,s in given+older+source:
        if s in seen:continue
        db,l=native(p)
        with closing(db):
            for j,a in sorted(actions(l).items()):
                if a['question']!='PlayerWindowChooseOne'or a['idx']is None or '医学教科书'not in a['chosen']:continue
                b,=db.execute('select save from states where seq=?',(j,)).fetchone()
                x=public(b)
                if x['act']!='c01109' or x['region']not in ('01113','01114')or x['actions']<2 or x['clues']>=3 or x['health']!=1 or x['used']or x['foes'] or x['here']<1:continue
                if x['menu'][a['idx']]!='01035#1':continue
                finder=x['region']+'#103Investigate'
                if finder not in x['menu']:continue
                yield dict(parent=rel(p),seed=s,seq=j,hp=x['health'],clues=x['clues'],actions=x['actions'],
                   assets=x['assets'],region=x['region'],menu=[a['idx'],x['menu'].index(finder)])
                seen.add(s);break
def plan():
    data=list(candidates())
    tasks=[]
    for t in data:
        if t['seed']==1934266735:continue
        for i in t['menu']:tasks.append([t['seed'],t['seq'],i,'timing'+str(i),t['parent']])
    save(d/'在场治疗.json',data)
    if tasks:write('在场治疗',tasks)
    print('candidate menus',len(data),'extra branches',len(tasks))
    for z in data:print(z['seed'],z['seq'],z['actions'],z['clues'],z['assets'])
def audit():
    files=read(d/'v17后续复测核对.json')
    if (d/'在场治疗.csv').exists():files+=read(d/'v17在场治疗核对.json')
    out=[]
    for t in read(d/'在场治疗.json'):
        pair=[]
        for i in t['menu']:
            r,=[z for z in files if z['seed']==t['seed']and z['root']==t['seq']and z['forced']==[i]]
            assert r['dll']==V17 and r['parentSha']==sha(d/t['parent'])and r['sha']==sha(d/r['file'])
            pair.append(dict(end=r['ending'],damage=r['damage'],hp=r['hp'],file=r['file']))
        out.append(dict(t,compare=pair))
    save(d/'治疗时点.json',out)
    print(Counter(t['compare'][0]['end']+t['compare'][1]['end'] for t in out))
if __name__=='__main__':(plan if sys.argv[1]=='plan'else audit)()

