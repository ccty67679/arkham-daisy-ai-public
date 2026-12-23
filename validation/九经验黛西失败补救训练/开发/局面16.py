"""Menu and visible-state extraction for solo Daisy. This offline module never calls the game."""
import sys,os,csv,json,hashlib,zipfile,re
from collections import Counter,defaultdict
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
d=Path(__file__).resolve().parent
root=d.parent
folder=root/'动作模型'
last=root.parent/'九经验黛西末动典籍训练'
early=root.parent/'九经验黛西前期生存训练'
old=root.parent/'九经验黛西动作价值训练'
sys.path.insert(0,str(old/'开发'))
from 窗口 import native,actions,snap,point,tok,code,closing,read
from 核验 import check
from 独立干预 import replay
V15='6B44FD83BA273990F42DAFCA788F9BA62BD0685021A26DC1404097B6CFF1DBD4'
FOLDERS={'v15':'末动典籍','v14':'前期生存','v13':'典籍追击','v12':'动作价值','v11':'攻撤','v10':'解围','v9':'法术收尾','v8':'行动余量','v7':'连续攻击'}
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest().upper()
def rel(p):return os.path.relpath(p,d).replace(chr(92),'/')
def save(p,data):p.write_text(json.dumps(data,ensure_ascii=False,indent=1),encoding='utf8')
def write(name,rows):
    with (d/(name+'.csv')).open('w',encoding='utf-8-sig',newline='')as f:
        w=csv.writer(f);w.writerow(['seed','seq','option','test','parent']);w.writerows(rows)
def archive(arm):
    nf=root.parent/('九经验黛西'+FOLDERS[arm]+'训练')/'新种子'
    k='v11'if arm=='v12' else arm
    for c in read(nf/'两批合并-原生配对.json')['cases']:
        t=c['groups'][k];p=nf/c['batch']/k/'留出'/k/'01002'/f"{c['seed']}.zip"
        assert t['recorded']=='Recorded' and sha(p)==t['auditInput']['archiveSha256'].upper()
        if k=='v15':assert read(p.with_suffix('.json'))['testedCompanion']==V15
        yield p,dict(seed=c['seed'],arm=arm,parent=rel(p))
def menu(b):
    x=point(b);g,e,m,q=snap(b)
    x['used']='Tome' in json.dumps(m.get('usedAdditionalActions',[]))
    x['play']={v:i for i,v in reversed(list(enumerate(x['menu']))) if v in x['hand'] and
               'InitiatePlayCardWithWindows' in json.dumps(q['choices'][i].get('messages'))}
    x['ready']=[v for v in x['foes'] if not v[2]]
    x['evades']=sum('Evade'in a for a in m.get('actionsTaken',[]) if type(a)==list)
    x['here']=tok(e['locations'][m['placement']['contents']],'Clue') if x['region']else 0
    x['boost']=any(a['type']['tag']=='UseSkillInPlaceOf'for k,group in g['gameModifiers'] if k.get('contents')=='c01002' for a in group)
    return x
def offers(x):
    k=x['menu'];p=x['play'];loc=x['region'];n=x['actions']
    if x['act']!='c01109' or loc not in ('01112','01113','01114') or not 1<=n<=3:return {}
    out={}
    def add(key,items):
        slots={c:p[c]if c in p else k.index(c)for c in items if c in p or ('#'in c and c in k)}
        if slots:out[key]=slots
    if len(x['ready'])==1 and x['ready'][0][0]=='01160' and '01160#101Evade'in k and x['evades']:
        add('retry',['01160#101Evade','07159','01060','01036','06201','01160#100Fight'])
    if not x['foes'] and not x['used']:
        if loc=='01112' and n==1 and x['clues']<3 and '01031'in p:
            add('hall',['01031','01114#104Move','01113#104Move'])
        if x['health']<=2:
            if '01035#1' in k:add('heal',['01035#1'])
            if '01035'in p and n==1 and not any(t[0]=='01035'for t in x['assets']):add('medical',['01035'])
    return out
def scan(item):
    p,a=item;db,l=native(p);rows=[]
    with closing(db):
        for j,z in sorted(actions(l).items()):
            if z['question']!='PlayerWindowChooseOne'or z['idx']==None:continue
            b,=db.execute('select save from states where seq=?',(j,)).fetchone()
            if b'c01109'not in b or not any(k in b for k in (b'c01031',b'c01035',b'c01160')):continue
            x=menu(b)
            for kind,opts in offers(x).items():
                rows.append(dict(a,seq=j,kind=kind,slots=opts,original=z['idx'],ref=x['menu'][z['idx']],text=z['chosen'],
                                 hp=x['health'],ordinary=x['actions'],clues=x['clues'],evades=x['evades'],round=x['round'],region=x['region']))
    return rows
def collect(arm):
    batch=list(archive(arm));assert len(batch)==96
    with ThreadPoolExecutor(3)as pool:cases=[a for part in pool.map(scan,batch)for a in part]
    save(d/('窗口'+arm+'.json'),cases)
    print(arm,Counter(t['kind']for t in cases),len(set(t['seed']for t in cases)),flush=True)
if __name__=='__main__':
    for arm in sys.argv[1:]:collect(arm)

