"""Offline inventory of native decision windows. No game process imports this module."""
import argparse,json,sqlite3,zipfile,re,collections,os,sys,hashlib
from pathlib import Path
from contextlib import closing
here=Path(__file__).resolve().parent
read=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
def native(p):
    with zipfile.ZipFile(p) as z:
        log=z.read('game.log').decode('utf-8-sig',errors='replace')
        data=z.read('gathering.sqlite')
        assert not any(n.endswith('-wal') and z.getinfo(n).file_size for n in z.namelist())
    db=sqlite3.connect(':memory:');db.deserialize(data)
    return db,log
def snap(raw):
    g=json.loads(raw)['snapshot']['game']
    e=g['gameEntities'];m=e['investigators']['c01002']
    q=g['gameQuestion'].get(m['playerId'],{})
    while 'question' in q:q=q['question']
    return g,e,m,q
def code(x):return x.get('cardCode','')[1:]
def tok(x,k):return dict(x.get('tokens',[])).get(k,0)
def point(raw):
    g,e,m,q=snap(raw)
    hand={c['contents']['id']:code(c['contents']) for c in m['hand'] if 'id' in c['contents']}
    assets={x['id']:code(x) for x in e['assets'].values()}
    area=code(e['locations'].get(m['placement'].get('contents'),{}))
    board=[(code(a),dict(a['tokens']),a.get('exhausted')) for a in e['assets'].values() if a['controller']=='c01002' and a['placement']['tag'] in ('InPlayArea','InThreatArea')]
    foes=[(code(a),tok(a,'Damage'),a['exhausted']) for a in e['enemies'].values() if a['placement'].get('contents')=='c01002']
    def label(c):
        a=c.get('ability',{});t=c.get('target',{}).get('contents')
        t=t if type(t)==str else ''
        verb=a.get('type',{}).get('actions',{}).get('contents')
        return str(hand.get(t) or assets.get(t) or (code(a)+'#'+str(a.get('index'))+str(verb or '') if a else c.get('label') or c.get('tag')))
    return dict(round=g['gameRoundCount'],region=area,act=next(iter(e['acts']),''),health=m['health']-tok(m,'Damage'),sanity=m['sanity']-tok(m,'Horror'),actions=m['remainingActions'],resources=tok(m,'Resource'),clues=tok(m,'Clue'),hand=list(hand.values()),assets=board,foes=foes,question=q.get('tag'),menu=[label(c) for c in q.get('choices',[])],priest=next((tok(x,'Damage') for x in e['enemies'].values() if code(x)=='01116'),None))
def actions(log):
    return {int(m[1]):dict(question=m[2],idx=int(m[3])-1 if m[3] else None,chosen=m[4].strip()) for m in re.finditer(r'^COMPANION_ACTION seat=1 seq=(\d+) question=(\S+) .*?options=(?:\d+)(?: id=A(\d+))?.*? choice=(.*)$',log,re.M)}
def readrun(p,allq=False):
    db,log=native(p); rec=actions(log)
    with closing(db):
        for i,b in db.execute('SELECT seq,save FROM states order by seq'):
            if i not in rec or (not allq and rec[i]['question'] not in ('PlayerWindowChooseOne','WindowChooseOne')):continue
            r=point(b);r.update(seq=i,**rec[i])
            yield r

