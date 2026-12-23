"""The native code and this audit use the same visible hand, board and legal menu."""
import sys,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'开发'))
from 局面17 import *
ICONS=read(root.parent/'九经验黛西典籍追击训练/动作模型/可投图标.json')['stats']
BOOKS={'01009','01031','01035','07159','60233'}
KINDS={'hall':('study','attic','cellar'),'heal':('return','medical','student')}
SCHEMA="""hp sanity cash cards round clues here sideAttic sideCellar evaded
bookCount full bag ally coat weak deep spell secrets armed
holdDeep holdSpell holdEvent holdStudent holdMed holdCoat holdWard promise
strength intellect will evade credits insight
atticClues cellarClues atticEnemy cellarEnemy hallEnemy
spareCash lastClue opening readyStart fundedRush urgent searchCost support supportIcons supply
healDeep healCover healWeak healReady noPower emergency testIcons bookOnly studentOnly""".split()
def public(b):
    x=menu(b)
    g,e,m,q=snap(b)
    rooms={code(a):a for a in e['locations'].values()}
    def room(card):
        t=rooms.get(card)
        if not t or not t['revealed']:return -1
        return min(2,tok(t,'Clue'))
    def enemy(card):
        t=rooms.get(card)
        return int(bool(t)and any(not a['exhausted'] and a['placement'].get('tag')=='AtLocation' and a['placement'].get('contents')==t['id'] for a in e['enemies'].values()))
    x['rooms']=[room('01113'),room('01114'),enemy('01113'),enemy('01114'),enemy('01112')]
    return x
def vec(x):
    h=x['hand'];board=x['assets'];state={u for u,z,v in board}
    if set(h)-set(ICONS):raise ValueError('unrecognized deck')
    armedDeep=any(u=='07159' and not v for u,z,v in board)
    spell=any(u=='01060' and z.get('Charge',0)>0 for u,z,v in board)
    secrets=sum(z.get('Secret',0)for u,z,v in board if u=='60233')
    armed=armedDeep or spell or secrets>=4
    damage='07159'in h or '01060'in h or '06201'in h
    cash=x['resources'];hp=x['health'];san=x['sanity'];cl=x['clues'];region=x['region']
    opening=region=='01112' and cl==0
    books=sum(u in BOOKS for u,z,v in board)
    ally='08083'in state;coat='02272'in state;weak='01009'in state;bag='01008'in state
    full=books>=(4 if bag else 2)
    def icons(i):return min(4,sum(ICONS[c][i] for c in h if c not in ('07032','01031','01035')))
    ii,wi,co,ev=[icons(j)for j in range(4)]
    med=x['play'].get('01035',-1)>=0 and '01035'not in state
    student=x['play'].get('08083',-1)>=0 and '08083'not in state
    hasWild='07032'in h
    out=[min(5,hp),min(9,san),min(7,cash),min(8,len(h)),min(6,x['round']),min(3,cl),min(x['here'],2),region=='01113',region=='01114',x['evades']>0,
         books,full,bag,ally,coat,weak,armedDeep,spell,min(5,secrets),armed,
         '07159'in h,'01060'in h,'06201'in h,'08083'in h,'01035'in h,'02272'in h,'01065'in h,hasWild,
         co,ii,wi,ev,'01088'in h,'01090'in h,*x['rooms'],
         cash>=5,cl==2,opening,opening and (armed or damage),opening and cash>=3 and (ii>=2 or hasWild),
         cl>=2 and armed,cash<=3 and not armed,ally or coat,ally and ii>=2,'01088'in h and cash<=3,
         armedDeep and cl>=3,cl>=3 and (ally or coat),weak and cl>=3,armed and cl>=3,not armed and not damage,
         cl>=3 and hp==1,ii>=2 and not weak,med and not student,student and not med]
    assert len(out)==len(SCHEMA),(len(out),len(SCHEMA))
    return list(map(int,out))
def frame(p,i):
    db,_=native(p)
    with closing(db):return db.execute('select save from states where seq=?',(i,)).fetchone()[0]
def features():
    rows=read(d/'训练清单.json')
    for t in rows:
        path=d/t['parent'];i=t['seq'];b=frame(path,i);x=public(b)
        assert hashlib.sha256(b).hexdigest()==t['state']
        assert slots(x)==(t['kind'],t['slots'])
        t['features']=vec(x);t['parentSha']=sha(path)
        # Confirm that identities, hidden deck/bag and card order are unnecessary.
        obj=json.loads(b);g=obj['snapshot']['game']
        for key in list(g):
            if any(w in key.lower()for w in ('deck','bag','chaos','random','seed','history')):del g[key]
        obj.pop('gameId',None)
        a=g['gameEntities']['investigators']['c01002']
        a['hand'].reverse()
        for key in list(a):
            if 'deck'in key.lower():del a[key]
        alt=public(json.dumps(obj).encode())
        assert vec(alt)==t['features']
        assert slots(alt)==slots(x)
    data=dict(schema=SCHEMA,points=rows)
    out=modeldir/'公开特征.json'
    if out.exists():assert data==read(out)
    else:save(out,data)
    print('menus',len(rows),'features',len(SCHEMA),'seeds',len(set(t['seed']for t in rows)))
if __name__=='__main__':features()

