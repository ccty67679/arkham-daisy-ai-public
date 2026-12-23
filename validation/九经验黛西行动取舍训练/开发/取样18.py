"""Build decision triples without using outcomes or future token draws to select them."""
from 局面18 import *
def plan():
    old=read(prior/'动作模型/样本.json')
    tasks=defaultdict(list);cases=[];seen=set()
    focus={(t['seed'],t['root'],t['forced'][0]):t for t in read(d/'v17定向复盘核对.json')}
    extras={(v['seed'],v['root'],v['forced'][0]):v for name in ('补充菜单','保护对比') for v in read(pd/('v17'+name+'核对.json'))}
    def add(t,version,reuse,normal=False):
        s=t['seed'];i=t['seq'];p=d/t['parent'];h=sha(p)
        assert (s,i)not in seen
        seen.add((s,i));refs=[]
        for j,v in enumerate(t['slots']):
            if v<0:refs.append(None);continue
            if (s,i,v)in focus and version=='v17' and focus[s,i,v]['parentSha']==h:
                path=d/focus[s,i,v]['file']
            elif (s,i,v)in extras and version=='v17'and extras[s,i,v]['parentSha']==h:
                path=pd/extras[s,i,v]['file']
            elif v in reuse:path=reuse[v]
            elif normal and t['orig']==v:path=p
            else:
                group='初探'+version if t['kind']=='hall' else '残血'+version
                tag=('door'if t['kind']=='hall'else'life')+str(v)
                tasks[group].append([s,i,v,tag,t['parent']])
                path=d/'同档'/f'{version}-{s}-{i}-{tag}.zip'
            refs.append(dict(path=rel(path),native=path.resolve()==p.resolve()))
        cases.append(dict(t,refs=refs,digest=h,version=version,split='check'if t['arm']=='v15'else'fit'))
    for arm in ('v17','v16','v15'):
        for t in read(d/(arm+'清点.json')):
            if t['kind']=='hall' or arm=='v17':add(t,arm,{},True)
    for v in old:
        if v['kind']=='hall' and (v['arm']in ('v15','v16') or v['clues']!=0):continue
        s=v['seed'];i=v['seq'];p=pd/v['parent']
        if (s,i)in seen:continue
        blob=frame(p,i)
        r=record(dict(seed=s,arm=v['arm'],parent=rel(p)),i,blob)
        if not r:continue
        reuse={j:pd/u['path']for j,u in zip(v['slots'],v['choices'])if j>=0}
        assert r['state']==v['state']
        ver='v17' if all((s,i,v)in focus for v in r['slots'] if v>=0)else v['follow']
        add(r,ver,reuse if ver==v['follow'] else {})
    assert not {t['seed']for t in cases if t['split']=='fit'}&{t['seed']for t in cases if t['split']=='check'}
    for name,rows in tasks.items():write(name,rows)
    save(d/'首步清单.json',cases)
    print('menus',Counter((v['kind'],v['version'],v['split'])for v in cases))
    print('games',len(set(v['seed']for v in cases)),'planned',[(k,len(u))for k,u in tasks.items()])
if __name__=='__main__':plan()

