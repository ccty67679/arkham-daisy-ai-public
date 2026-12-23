"""Regression check for two Promise of Power cards when two or three actions remain."""
from 局面18 import *
sys.path.insert(0,str(m))
from 实装检查 import parser,values,COLS
def trace(p):
    db,l=native(p)
    with closing(db):
        moves,scores,*_=parser(l,read(p.with_suffix('.json')))
        for i,t in scores.items():
            x=public(db.execute('select save from states where seq=?',(i,)).fetchone()[0])
            observed=list(map(int,t['x'].split(',')))
            mismatch={k:[u,v]for k,u,v in zip(COLS,observed,values(x),strict=True)if u!=v}
            yield i,dict(diff=mismatch,icons=observed[COLS.index('initiative')],copies=x['hand'].count('07032'),
                         action=moves[i]['chosen'],ordinary=x['actions'])
def run(arm):
    regs=[];n=0;compare=0
    for p in sorted((d/'同档').glob('p1-*.zip')):
        q=p.with_name(arm+p.name[2:])
        a=dict(trace(p));b=dict(trace(q));n+=len(a)
        assert not any(t['diff']for t in b.values())
        for i,t in a.items():
            if not t['diff']:continue
            assert t['diff']=={'initiative':[1,2]} and t['ordinary']>=2 and t['copies']==2
            assert b[i]['icons']==2 and replay(p,i)[0][:i+1]==replay(q,i)[0][:i+1]
            regs.append(dict(seed=int(p.stem.split('-')[1]),step=i,original=t,corrected=b[i],before=rel(p),after=rel(q)))
        compare+=1
    assert len(regs)==4 and compare==84
    group=dict(priorMenus=n,comparedStarts=compare,mismatches=regs)
    save(d/'双同名牌回归.json',group)
    print(n,compare,[(u['seed'],u['step'],u['original']['action']==u['corrected']['action'])for u in regs])
if __name__=='__main__':run(sys.argv[1])

