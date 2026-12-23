"""Revalidate terminal outcome, exact saved states and legal choices before forming a target."""
from 局面特征 import *
V15=read(root.parent/'九经验黛西末动典籍训练/开发/冻结记录.json')['sha256']
DLL=dict(v15=V15,v16=V16,v17=V17)
UTILITY={'胜':1.,'撤':.4,'败':0.}
def audit(t):
    p=d/t['parent'];j=t['seq'];key=t['seed']
    b=frame(p,j);x=public(b)
    assert sha(p)==t['digest']and values(x)==t['x']and options(x)==(t['kind'],t['slots'])
    opts=[];labels=[];seen=set()
    for opt,ref in zip(t['slots'],t['refs'],strict=True):
        if opt<0:
            assert not ref
            opts.append(None);labels.append(None);continue
        file=(d/ref['path']).resolve(strict=True)
        if ref['native']:
            assert p.resolve()==file and t['orig']==opt
            v=check(file)
            db,l=native(file)
            with closing(db):
                assert actions(l)[j]['idx']==opt
        else:
            v=check(file,p,j,opt)
            assert v['parentSha']==t['digest']and len(v['verified'])==4 and v['newSelection']==x['menu'][opt]
        db,l=native(file)
        with closing(db):
            h,=db.execute('select payload_hash from requests where expected_seq=? and committed_seq=?',(j,j+1)).fetchone()
            assert h and h not in seen
            seen.add(h)
        assert v['seed']==key and v['source']=='Recorded' and v['dll']==DLL[t['version']],(key,opt,v['dll'],t['version'])
        opts.append(dict(option=opt,action=x['menu'][opt],end=v['ending'],hp=v['hp'],san=v['san'],damage=v['damage'],round=v['round'],
                         hash=v['sha'],request=h,source=ref['path'],native=ref['native']))
        labels.append(UTILITY[v['ending']])
    assert len(seen)>=2
    return dict(t,variants=opts,y=labels)
def verify(mode):
    data=read(m/'输入.json');assert data['schema']==COLS
    points=data['points']
    assert len({(t['seed'],t['seq'])for t in points})==len(points)
    assert not {t['seed']for t in points if t['split']=='fit'} & {t['seed']for t in points if t['split']=='check'}
    if mode=='all':jobs=['life','v17','v16','book','check']
    else:jobs=[mode]
    for k in jobs:
        filt={'life':lambda t:t['kind']=='life','book':lambda t:t['kind']=='hall'and t['arm'] not in ('v15','v16','v17'),
             'check':lambda t:t['kind']=='hall' and t['split']=='check',
             'v16':lambda t:t['kind']=='hall' and t['arm']=='v16','v17':lambda t:t['kind']=='hall' and t['arm']=='v17'}
        subset=[t for t in points if filt[k](t)]
        f=d/('标签'+k+'.json')
        answers=[audit(t)for t in subset]
        if f.exists():assert answers==read(f)
        else:save(f,answers)
        print(k,len(answers),sum(sum(u is not None for u in t['variants'])for t in answers),flush=True)
def combine(include):
    inputs=['life','v17','v16','book']+(['check']if include else [])
    order=[t for k in inputs for t in read(d/('标签'+k+'.json'))if include or t['split']=='fit']
    assert len(order)==(405 if include else 303)
    assert len({(r['seed'],r['seq'])for r in order})==len(order)
    paths=set()
    for r in order:
        for opt in r['variants']:
            if not opt:continue
            f=(d/opt['source']).resolve(strict=True)
            assert sha(f)==opt['hash']
            if not opt['native']:assert f not in paths
            paths.add(f)
    if include:
        assert [v for v in order if v['split']=='fit']==read(d/'开发样本.json')
        target=m/'样本.json'
    else:target=d/'开发样本.json'
    if target.exists():assert read(target)==order
    else:save(target,order)
    print('sample totals',len(order),len(set(t['seed']for t in order)),sum(sum(v is not None for v in t['variants'])for t in order),len(paths))
if __name__=='__main__':
    cmd=sys.argv[1]
    if cmd in ('fit','combine'):combine(cmd=='combine')
    else:verify(cmd)

