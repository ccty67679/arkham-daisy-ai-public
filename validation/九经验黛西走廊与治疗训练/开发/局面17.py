"""Public menu samples for Standard Gathering. Archive and RNG identities stay offline."""
import os,sys,zipfile,json,csv,hashlib,math,re
from pathlib import Path
from collections import Counter,defaultdict
from concurrent.futures import ThreadPoolExecutor
d=Path(__file__).resolve().parent
root=d.parent
modeldir=root/'动作模型'
nf=root/'新种子'
last=root.parent/'九经验黛西失败补救训练'
early=root.parent/'九经验黛西前期生存训练'
old=root.parent/'九经验黛西动作价值训练'
sys.path.append(str(last/'开发'))
from 局面16 import menu,native,snap,code,point,tok,closing,actions,read,FOLDERS,archive,replay,check,sha,V15
V16='F9E8E0EA9505AA38B47DBC80CDF91E2E6858F17BCECEA78B21F589AB4CA716EC'
ARCH=dict(v16='失败补救',**FOLDERS)
# Historical diagnostics are routinely selected by old policy, not fresh games.
TEST=('v8','v12')
HALL=('01031','01113#104Move','01114#104Move')
HEAL=('01112#104Move','01035','08083')
def save(path,v):path.write_text(json.dumps(v,ensure_ascii=False,indent=1),encoding='utf8')
def rel(p):return os.path.relpath(p,d).replace(chr(92),'/')
def write(name,rows):
    with (d/(name+'.csv')).open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f);w.writerow(['seed','seq','option','test','parent']);w.writerows(rows)
def fresh(arm):
    if arm!='v16':
        for p,t in archive(arm):
            yield p,dict(t,parent=rel(p))
        return
    p0=last/'新种子'
    for case in read(p0/'两批合并-原生配对.json')['cases']:
        z=case['groups'][arm];s=case['seed']
        p=p0/case['batch']/'v16/留出/v16/01002'/f'{s}.zip'
        assert z['recorded']=='Recorded' and sha(p)==z['auditInput']['archiveSha256'].upper() and read(p.with_suffix('.json'))['testedCompanion']==V16
        yield p,dict(seed=s,arm=arm,parent=rel(p))
def slots(x):
    k=x['menu'];p=x['play'];loc=x['region']
    if x['act']!='c01109' or x['actions']!=1 or x['foes'] or x['used']:return
    if loc=='01112' and x['clues']<3:
        if HALL[0]in p and all(q in k for q in HALL[1:]):
            return 'hall',[p[HALL[0]],k.index(HALL[1]),k.index(HALL[2])]
    if loc in ('01113','01114')and x['health']==1 and HEAL[0]in k:
        board={u[0]for u in x['assets']}
        a,b=[p.get(t,-1) if t not in board else -1 for t in HEAL[1:]]
        if max(a,b)>=0:return 'heal',[k.index(HEAL[0]),a,b]
def brief(b,x,kind,opts,t,j,origin):
    return dict(t,seq=j,origin=origin,kind=kind,slots=opts,hp=x['health'],clues=x['clues'],room=x['region'],
                hand=sorted(x['hand']),equipped=sorted(v[0]for v in x['assets']),cash=x['resources'],
                ev=x['evades'],round=x['round'],san=x['sanity'],state=hashlib.sha256(b).hexdigest())
def scan(job):
    p,t,origin=job;rows=[]
    db,l=native(p)
    with closing(db):
        for j,a in sorted(actions(l).items()):
            if a['question']!='PlayerWindowChooseOne' or a['idx']is None:continue
            b,=db.execute('select save from states where seq=?',(j,)).fetchone()
            if b'"remainingActions":1,'not in b or b'c01109' not in b:continue
            if b'"Damage",4]'not in b and (origin!='normal' or b'c01031'not in b):continue
            x=menu(b);z=slots(x)
            if z and (origin=='normal' or z[0]=='heal'):
                rows.append(brief(b,x,*z,t,j,origin))
    return rows
def sources():
    dupe={}
    for arm,label in ARCH.items():
        src=root.parent/('九经验黛西'+label+'训练')/'新种子'
        for q in read(src/'两批合并-原生配对.json')['cases']:
            assert dupe.setdefault(q['seed'],arm)==arm
    return dupe
def extra():
    arms=sources();out=[]
    for prev,version in [(last,'v15'),(last,'p2'),(root.parent/'九经验黛西末动典籍训练','v14'),(early,'v13')]:
        todo=[]
        for p in sorted((prev/'开发/同档').glob(version+'-*.zip')):
            stem=p.stem.split('-')
            if len(stem)!=4 or not stem[1].isdigit():continue
            s=int(stem[1])
            if s in arms:todo.append((p,dict(seed=s,arm=arms[s],parent=rel(p)),'extra'))
        with ThreadPoolExecutor(3)as pool:
            cases=[t for zz in pool.map(scan,todo)for t in zz]
        out+=cases
        print(prev.name,version,len(todo),len(cases),flush=True)
    save(d/'补充候选.json',out)
def collect():
    found=[]
    for arm in ARCH:
        todo=[(p,t,'normal')for p,t in fresh(arm)];assert len(todo)==96
        with ThreadPoolExecutor(3)as pool:
            cases=[t for z in pool.map(scan,todo)for t in z]
        print(arm,len(cases),Counter(t['kind']for t in cases),flush=True)
        found+=cases
    save(d/'正式候选.json',found)
if __name__=='__main__':{'main':collect,'extra':extra}[sys.argv[1]]()

