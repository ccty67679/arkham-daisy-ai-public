import sys,csv,collections,json,hashlib
from pathlib import Path
d=Path(__file__).resolve().parent
prev=d.parents[1]/'九经验黛西动作价值训练'/'开发'
sys.path.insert(0,str(prev))
from 核验 import check,read
def run(name,arm):
    cfg={'v13':d.parents[1]/'九经验黛西典籍追击训练'/'开发','v14':d.parents[1]/'九经验黛西前期生存训练'/'开发','v15':d.parents[1]/'九经验黛西末动典籍训练'/'开发','v16':d.parents[1]/'九经验黛西失败补救训练'/'开发','v17':d.parents[1]/'九经验黛西走廊与治疗训练'/'开发','v18':d}.get(arm,d/'试版'/arm)
    sha=read(cfg/'冻结记录.json')['sha256']
    reports=[]
    for t in csv.DictReader((d/(name+'.csv')).open(encoding='utf-8-sig')):
        i=int(t['seq']);s=int(t['seed'])
        p=d/'同档'/f"{arm}-{s}-{i}-{t['test']}.zip"
        parent=(d/t['parent']).resolve(strict=True)
        r=check(p,parent,i,int(t['option']) if t['option'] else None)
        assert r['source']=='Recorded' and r['dll']==sha and r['seed']==s and len(r['verified'])==4
        r.update(file=p.relative_to(d).as_posix(),parent=t['parent'],test=t['test'])
        reports.append(r)
    (d/f'{arm}{name}核对.json').write_text(json.dumps(reports,ensure_ascii=False,indent=1),encoding='utf8')
    print(arm,name,len(reports),collections.Counter(r['ending'] for r in reports))
if __name__=='__main__':run(*sys.argv[1:])

