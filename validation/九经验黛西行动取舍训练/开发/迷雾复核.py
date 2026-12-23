"""How often did a two-clue Daisy face Obscuring Fog with another clue available?"""
from 局面18 import *
def run():
    earlier=read(d/'线索停滞选点.json')
    known={(u['seed'],u['step']):u for g in earlier['games']for u in g['choices']}
    docs=read(nf/'两批合并-原生配对.json')['cases']
    events=[];found=set()
    for c in docs:
        s=c['seed'];p=nf/c['batch']/'v18/留出/v18/01002'/f'{s}.zip'
        db,l=native(p)
        scored={}
        for line in l.splitlines():
            if not line.startswith('COMPANION_EARLY ') or 'kind=invest ' not in line:continue
            v=dict(z.split('=',1)for z in line.split()[1:] if '='in z)
            x=[int(n)for n in v['x'].split(',')]
            scored[int(v['seq'])]=dict(gate=v['gate'],gain=float(v['q1'])-float(v['q0']),votes=int(v['votes']),high=x[9],icons=x[30],
                 searched=x[60],backpack=x[37],component=x[38],cash=x[5])
        with closing(db):
            for j,t in sorted(actions(l).items()):
                if t['question']!='PlayerWindowChooseOne' or t['idx']is None:continue
                b=db.execute('select save from states where seq=?',(j,)).fetchone()[0]
                if b'c01109'not in b:continue
                x=public(b)
                if x['act']!='c01109'or x['clues']!=2 or x['foes']or x['actions']<1 or x['here']<=0 or x['region']not in ('01113','01114'):continue
                label=x['region']+'#103Investigate'
                if label not in x['menu']:continue
                game=json.loads(b)['snapshot']['game']['gameEntities']
                room=next(i for i,r in game['locations'].items()if r['cardCode']=='c'+x['region'])
                fog=any(y['cardCode']=='c01168' and (y.get('placement')or{}).get('contents')==room for y in game['treacheries'].values())
                if (s,j) in known:found.add((s,j))
                events.append(dict(seed=s,seq=j,round=x['round'],fog=fog,choice=t['chosen'],invest=x['menu'][t['idx']]==label,
                                   result=c['groups']['v18']['category'],priest=c['groups']['v18']['priest']['category'],early=scored.get(j)))
    assert found==set(known)
    rows=[v for v in events if v['fog']]
    counts=Counter(t['seed']for t in rows)
    unique={v['seed']:v['result']for v in rows}
    long=[dict(seed=s,menus=n,invest=sum(t['invest'] for t in rows if t['seed']==s),result=unique[s])for s,n in counts.most_common()]
    summary=dict(allMenus=len(events),eligible=len(set(v['seed']for v in events)),fog=len(rows),games=len(unique),ends=Counter(unique.values()),
                 sortedGames=long,blocked=Counter(v['early']['gate']for v in rows if v['early']and not v['invest']))
    save(d/'迷雾核查.json',dict(summary=summary,events=events))
    print(summary)
if __name__=='__main__':run()

