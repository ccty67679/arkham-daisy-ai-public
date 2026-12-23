"""Diagnose missed progress only after the official scores and frozen decisions have been sealed."""
from 局面18 import *
def plan():
    cases=read(nf/'两批合并-原生配对.json')['cases']
    assert read(nf/'实装复算.json')['summary']['unchanged']==94
    files=[];points=[];summary=[]
    for c in cases:
        g=c['groups']['v18']
        if g['category']!='defeated'or g['priest']['category']!='notSeen':continue
        s=c['seed']
        p=nf/c['batch']/'v18/留出/v18/01002'/f'{s}.zip'
        assert sha(p)==g['auditInput']['archiveSha256'].upper()
        db,l=native(p);choices=[];done=set()
        with closing(db):
            for j,a in sorted(actions(l).items()):
                if a['question']!='PlayerWindowChooseOne' or a['idx']is None:continue
                blob=db.execute('select save from states where seq=?',(j,)).fetchone()[0]
                if b'c01109'not in blob:continue
                x=public(blob)
                if x['act']!='c01109'or x['clues']!=2 or x['foes']or x['actions']<1 or x['here']<=0 or x['region']not in ('01113','01114'):continue
                kind=x['region']+'#103Investigate'
                if kind not in x['menu']:continue
                k=x['menu'].index(kind)
                moves=x['menu'];orig=a['idx'];search=orig==k
                opt=dict(seed=s,step=j,round=x['round'],location=x['region'],hp=x['health'],san=x['sanity'],cash=x['resources'],
                         acts=x['actions'],free=not x['used'],old=a['chosen'],base=orig,search=k,investigated=search,menu=moves,ref=rel(p))
                choices.append(opt)
                if search:continue
                first=not done
                take=first or (s==647227008 and (x['round']not in done or j in [117,121,134,153,157,161,173,178]))
                done.add(x['round'])
                if not take:continue
                opt['initial']=first
                options={k,orig}
                if s==647227008 and j in (153,157):
                    options.update(i for i,y in enumerate(moves)if y in ('01031#1','01112#104Move'))
                if s==647227008 and j==134:options.add(x['play']['08083'])
                opt['forced']=sorted(options)
                points.append(opt)
                for i in sorted(options):files.append([s,j,i,'stall'+str(i),rel(p)])
        summary.append(dict(seed=s,choices=choices))
    assert len(summary)==20
    save(d/'线索停滞选点.json',dict(games=summary,points=points))
    write('线索停滞',files)
    print('games',len(summary),'eligible',sum(bool(t['choices'])for t in summary),'first non-investigations',sum(t['initial']for t in points),'menus',len(points),'runs',len(files))
    print([(v['seed'],v['step'],v['old']) for v in points])
if __name__=='__main__' and sys.argv[1]=='plan':plan()

