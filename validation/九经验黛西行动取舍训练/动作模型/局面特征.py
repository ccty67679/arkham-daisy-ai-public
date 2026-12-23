"""Extract only the currently observable decision. Never provide identities or outcomes to score()."""
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'开发'))
from 局面18 import *
SCOLS="""hp sanity cash cards round clues here sideAttic sideCellar evaded
bookCount full bag ally coat weak deep spell secrets armed
holdDeep holdSpell holdEvent holdStudent holdMed holdCoat holdWard promise
strength intellect will evade credits insight
atticClues cellarClues atticEnemy cellarEnemy hallEnemy""".split()
EXTRA="""actions free lowfund armedBoth exhausted wardIcons wildSecond intellectPairs shield safeHand
clueSoon oneLeft spendAll initiative canFight protects lowSan readyBackup withArmor
staged roomRisk fastStudy promises handAid hardReady healSafe canWait""".split()
COLS=SCOLS+EXTRA
def values(x):
    a=dict(zip(SCHEMA,vec(x),strict=True))
    h=x['hand'];z=x['assets']
    cash=x['resources'];cl=x['clues'];hp=x['health'];san=x['sanity'];act=x['actions']
    # Ally/coat tokens are visible. Do not use a newly drawn card in the forecast.
    armor=any(k=='02272' and cnt.get('Damage',0)<1 for k,cnt,ex in z)
    ally=any(k=='08083' and cnt.get('Damage',0)<1 for k,cnt,ex in z)
    ready=a['deep']+a['spell']+int(a['secrets']>=4)
    wild=h.count('07032')
    power=a['holdEvent'] or a['holdDeep'] or a['holdSpell']
    spare=a['intellect']>=2
    xtra=[act,not x['used'],cash<=2,ready>=2,any(c=='07159'and ex for c,t,ex in z),
          h.count('05032'),wild and (spare or wild>1),min(2,h.count('01090')+h.count('01093')+wild),armor or ally,
          a['intellect']>=2 and not a['weak'],cl>=2 and x['here']>0,cl<3 and x['here']==1,cash==2 and a['holdStudent'],
          max(wild,int(spare)) if act>=2 else 0,ready>0 or power,armor or a['holdCoat'],san<=3,
          ready>0 and (power or ready>1),ready>0 and (armor or ally),ready>0 and act>=2,
          hp<4 or a['hallEnemy'],cash>=5 and not x['used'],wild>0 and cash>=4,not ally and a['holdStudent'] and cash>=2,
          wild>0 and (power or a['credits']),ready>=2 and a['holdStudent'],(armor or ally) and x['here']>0 and cl<3]
    feats=[a[k]for k in SCOLS]+list(map(int,xtra))
    assert len(feats)==len(COLS) and SCOLS==SCHEMA[:len(SCOLS)]
    return feats
def scrub(blob):
    raw=json.loads(blob);game=raw['snapshot']['game'];inv=game['gameEntities']['investigators']['c01002']
    raw.pop('gameId',None)
    for obj in [game,inv]:
        for key in list(obj):
            if any(s in key.lower()for s in ('deck','seed','bag','history','random','chaos')):del obj[key]
    inv['hand'].reverse()
    return json.dumps(raw).encode()
def inspect(t):
    p=d/t['parent']
    assert sha(p)==t['digest']
    b=frame(p,t['seq'])
    assert hashlib.sha256(b).hexdigest()==t['state']
    x=public(b);y=public(scrub(b))
    assert values(x)==values(y) and options(x)==options(y)==(t['kind'],t['slots'])
    return dict(t,x=values(x))
def build():
    loc=m/'输入.json'
    a=read(d/'首步清单.json')
    v=dict(schema=COLS,points=[inspect(t) for t in a])
    if loc.exists():assert v==read(loc)
    else:save(loc,v)
    print('visible features checked',len(a),len(COLS),len(set(t['seed']for t in a)))
if __name__=='__main__':build()

