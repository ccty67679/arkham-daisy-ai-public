"""Keep the original comparison if a resumed trajectory later differs."""
from 局面18 import *
def run():
    refs=read(nf/'单步归因.json');events=read(nf/'实装复算.json')['events']
    issues=[];out=[]
    for row in refs['value']:
        s=row['seed'];steps=[e for e in events if e['seed']==s and e['changed']]
        assert steps and steps[0]['seq']==row['seq']
        for side,(arm,mode) in enumerate([('v17','base'),('v18','submitted')]):
            ref=nf/steps[0]['batch']/arm/'留出'/arm/'01002'/f'{s}.zip'
            p=d/row['branches'][side]['file']
            refstates,_=replay(ref,row['seq']);states,_=replay(p,row['seq'])
            assert refstates[:row['seq']+2]==states[:row['seq']+2]
            if refstates==states:
                assert side==0 or len(steps)==1;continue
            j=next((k-1 for k,(a,b)in enumerate(zip(refstates,states))if a!=b),min(len(states),len(refstates))-1)
            details=[]
            for f in [p,ref]:
                db,l=native(f)
                with closing(db):
                    move=actions(l).get(j,{})
                    details.append(dict(idx=move.get('idx'),action=move.get('chosen')))
            rec=dict(seed=s,first=row['seq'],branch=mode,diverges=j,actions=details,file=rel(p),actual=rel(ref),
                     startOnly=row['branches'][side]['ending'],end=row['newEnd']if side else row['origEnd'])
            if side and len(steps)>1 and steps[1]['seq']==j:
                assert steps[1]['base']==details[0]['idx']and steps[1]['submitted']==details[1]['idx']
                out.append(rec)
            else:issues.append(rec)
    result=dict(later=out,unexplained=issues,technical=refs['technical'])
    save(d/'续手核查.json',result)
    print('further changes',len(out),'replay differences',issues,'incidents',[(r['seed'],r['version'],r['same'],r['first'],r['repeat'])for r in refs['technical']])
if __name__=='__main__':run()

