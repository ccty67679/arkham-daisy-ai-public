"""Archive access and visible decision sets for round 18. All paths are relative to the round directory."""
from pathlib import Path
import sys,csv,os,json,re,hashlib,zipfile
from collections import defaultdict,Counter
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
d=Path(__file__).resolve().parent
root=d.parent
prior=root.parent/'九经验黛西走廊与治疗训练'
pd=prior/'开发'
m=root/'动作模型'
nf=root/'新种子'
sys.path[:0]=[str(pd),str(prior/'动作模型')]
from 局面17 import read,check,sha,menu,point,native,replay,actions,snap,code,tok,ARCH,HALL,HEAL,V16
from 特征17 import public,frame,vec,SCHEMA,ICONS
V17='30FF2C922DBE0633CEF5ABBC82246FECB99EEBD13B3AA0262845AD44C632254C'
def rel(p):return os.path.relpath(p,d).replace(chr(92),'/')
def save(path,v):path.write_text(json.dumps(v,ensure_ascii=False,indent=1),encoding='utf8')
def write(name,rows):
    assert len({(int(r[0]),int(r[1]),r[3])for r in rows})==len(rows)
    with (d/(name+'.csv')).open('w',encoding='utf-8-sig',newline='')as f:
        w=csv.writer(f);w.writerow(['seed','seq','option','test','parent']);w.writerows(rows)
def fresh(arm):
    folder=prior if arm=='v17' else root.parent/('九经验黛西'+ARCH[arm]+'训练')
    folder=folder/'新种子'
    label='v11' if arm=='v12' else arm
    for row in read(folder/'两批合并-原生配对.json')['cases']:
        s=row['seed'];a=row['groups'][label]
        p=folder/row['batch']/label/'留出'/label/'01002'/f'{s}.zip'
        assert a['recorded']=='Recorded' and sha(p)==a['auditInput']['archiveSha256'].upper()
        yield p,dict(seed=s,arm=arm,parent=rel(p))
def options(x):
    if x['act']!='c01109' or x['foes'] or not 1<=x['actions']<=3 or set(x['hand'])-set(ICONS):return
    a=x['menu'];p=x['play'];room=x['region']
    ix=lambda q:a.index(q)if q in a else -1
    if room=='01112' and x['clues']==0 and x['rooms'][:2]==[-1,-1] and all(q in a for q in HALL[1:]):
        return 'hall',[p.get('01031',-1) if not x['used'] and x['actions']==1 else -1,ix(HALL[1]),ix(HALL[2])]
    if room in ('01113','01114') and x['health']==1 and HEAL[0]in a and x['actions']==1 and not x['used']:
        board={c for c,_,_ in x['assets']}
        opt=[ix(HEAL[0]),*(p.get(c,-1)if c not in board else -1 for c in HEAL[1:]),ix(room+'#103Investigate') if x['clues']<3 and x['here']>0 else -1]
        if max(opt[1:3])>=0:return 'life',opt
def record(info,i,blob,z=None):
    x=public(blob);k=options(x)
    if not k:return
    kind,slots=k;orig=z['idx'] if z else -1
    return dict(info,seq=i,kind=kind,slots=slots,orig=orig,ch=x['menu'][orig]if orig>=0 else None,act=x['actions'],cl=x['clues'],round=x['round'],hp=x['health'],san=x['sanity'],cash=x['resources'],hand=sorted(x['hand']),assets=x['assets'],room=x['region'],state=hashlib.sha256(blob).hexdigest())
def scan(job):
    p,t=job;db,l=native(p);seen=set();rows=[]
    with closing(db):
        for j,a in sorted(actions(l).items()):
            if a['question']!='PlayerWindowChooseOne' or a['idx']is None:continue
            b,=db.execute('select save from states where seq=?',(j,)).fetchone()
            if b'c01109'not in b or b'"Damage",4]'not in b and (b'c01112'not in b or 'hall'in seen):continue
            c=record(t,j,b,a)
            if not c or c['kind']in seen or c['orig']not in c['slots']:continue
            if c['kind']=='hall':seen.add('hall')
            rows.append(c)
    return rows
def collect():
    for arm in ['v17','v16','v15','v14','v13','v12','v11','v10','v9','v8','v7']:
        src=list(fresh(arm));assert len(src)==96
        with ThreadPoolExecutor(3)as ex:
            rows=[r for batch in ex.map(scan,src)for r in batch]
        print(arm,len(rows),Counter((r['kind'],r['act'],r['slots'][0]>=0)for r in rows),flush=True)
        save(d/(arm+'清点.json'),rows)
if __name__=='__main__':collect()

