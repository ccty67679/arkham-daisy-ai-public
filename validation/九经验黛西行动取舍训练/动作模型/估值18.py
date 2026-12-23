"""Fit and audit paired action advantages. Cross-validation and bags group by source seed."""
from 局面特征 import *
import numpy as np
BAGS=96
# Each target uses the difference in utilities from the same menu and continuation engine.
EDGES={'rooms':('hall',2,1),'study':('hall',0,(1,2)),'medical':('life',1,0),'student':('life',2,0),
       'search':('life',3,0),'overBook':('life',3,1),'overAlly':('life',3,2)}
FOCUS={
'hall':'hp sanity cash actions round cards armed holdEvent intellect insight promise wildSecond evaded lowfund lowSan armedBoth deep spell wardIcons shield initiative safeHand promises hardReady fastStudy roomRisk intellectPairs',
'life':'sanity cash clues here sideAttic lowfund armedBoth shield full deep spell weak evaded armed readyBackup withArmor oneLeft wardIcons lowSan spendAll healSafe canWait protects holdCoat handAid'}
def target(r,k):
    kind,a,b=EDGES[k]
    if r['kind']!=kind:return None
    y=r['y'];other=b if isinstance(b,tuple)else(b,)
    if y[a] is None or any(y[z]is None for z in other):return None
    return y[a]-sum(y[z] for z in other)/len(other)
def data(rows,k):
    sub=[v for v in rows if target(v,k)is not None]
    X=np.asarray([v['x'] for v in sub],dtype=float);y=np.array([target(v,k)for v in sub])
    assert len(set(t['seed'] for t in sub))==len(y)
    origins=np.array([t['arm']for t in sub])
    return X,y,origins
def fit(X,y,w,k,lam,detail):
    assert len(y)and w.sum()>0
    w=w/w.sum();mu=w@X;center=w@y
    allowed=FOCUS[EDGES[k][0]].split()
    scale=np.array([1. if u in allowed else detail for u in COLS])/np.maximum(.60,np.sqrt(w@((X-mu)**2)))
    Z=(X-mu)*scale
    beta=np.linalg.solve(Z.T@(Z*w[:,None])+np.eye(Z.shape[1])*lam,Z.T@(w*(y-center)))*scale
    return np.r_[center-mu@beta,beta]
def project(X,beta):
    return beta[0]+X@beta[1:]
def calibrate(rows,k):
    X,y,origins=data(rows,k);n=len(y)
    assert len(np.unique(origins))>=2 and n>=8
    cv=[]
    for detail in (0.,.5,1.):
        for lam in (1.,3.,9.,27.,81.):
            p=np.zeros(n);mean=np.zeros(n)
            for tag in np.unique(origins):
                z=origins==tag
                b=fit(X[~z],y[~z],np.ones(sum(~z)),k,lam,detail)
                p[z]=project(X[z],b);mean[z]=y[~z].mean()
            cv.append(dict(lam=lam,scale=detail,mse=float(np.mean((p-y)**2)),signUtility=float(np.mean(np.sign(p)*y))))
    best=min(cv,key=lambda t:t['mse'])
    # The public rollout scores are a mean across repeated paired-seed fits.
    rng=np.random.default_rng(180400+list(EDGES).index(k))
    weights=[fit(X,y,np.bincount(rng.integers(0,n,n),minlength=n),k,best['lam'],best['scale']).tolist() for _ in range(BAGS)]
    info=dict(n=n,nonTie=int(sum(y!=0)),average=float(y.mean()),blind=float(np.mean(y*y)),constant=float(np.mean((y-mean)**2)),
              chosen=best,hyperparameters=cv,origins=Counter(map(str,origins)))
    print(k,n,round(info['blind'],5),round(info['constant'],5),best,flush=True)
    return weights,info
def score(model,x):
    assert model['schema']==COLS and model['targets']==list(EDGES)
    a=np.asarray(model['coefficients'])@np.asarray([1,*x],dtype=float)
    # study is relative to the mean of the rooms. Convert to study vs attic, study vs cellar.
    a=np.vstack([a,a[1]+.5*a[0],a[1]-.5*a[0]])
    return dict(q=a.mean(axis=1).tolist(),votes=(a>1e-10).sum(axis=1).tolist())
def run(mode):
    if mode=='historical':
        assert (d/'冻结记录.json').exists()
        model=read(m/'权重.json');rows=read(m/'样本.json')
        hold=[t for t in rows if t['split']=='check']
        assert not {t['seed']for t in hold}&{t['seed'] for t in rows if t['split']=='fit'}
        summary={}
        for idx,k in enumerate(EDGES):
            X,y,_=data(hold,k)
            if not len(y):continue
            pred=project(X,np.mean(model['coefficients'][idx],axis=0))
            loss=(pred-y)**2-y**2
            gen=np.random.default_rng(180600+idx)
            diff=gen.choice(loss,(20000,len(y))).mean(axis=1)
            summary[k]=dict(support=len(y),nonTie=int(sum(y!=0)),zero=float(np.mean(y*y)),mse=float(np.mean((pred-y)**2)),
                           interval=np.quantile(diff,[.025,.975]).tolist(),topNet=float(np.sign(pred)@y))
        save(d/'历史误差.json',summary);print(summary);return
    if mode=='life':
        sub=[v for v in read(d/'标签life.json') if v['split']=='fit']
        for k in list(EDGES)[2:]:
            b,f=calibrate(sub,k)
            for r in sub:
                if r['seed']not in [1471965521,1934266735,135669227,338281287,746952033,1153220767]or target(r,k)is None:continue
                a=np.array(b)@np.r_[1,r['x']]
                print(r['seed'],round(a.mean(),4),sum(a>0),target(r,k))
        return
    rows=read(d/'开发样本.json')
    assert all(t['split']=='fit'and t['arm']!='v15' for t in rows)
    model=dict(schema=COLS,targets=list(EDGES),bags=BAGS,coefficients=[],seeds=len(set(r['seed']for r in rows)),menus=len(rows))
    diag={}
    for k in EDGES:
        w,diag[k]=calibrate(rows,k)
        model['coefficients'].append(w)
    for title,content in [('校准',diag),('权重',model)]:
        output=m/(title+'.json')
        if output.exists() or mode=='check':assert read(output)==content
        else:
            assert mode=='train' and not (d/'冻结记录.json').exists()
            save(output,content)
if __name__=='__main__':run(sys.argv[1])

