"""Historical follow-up for two-HP student timing. Never selects on branch outcomes."""
from 局面18 import *
FOCAL=135669227
def find(job):
    p,t=job
    db,l=native(p)
    with closing(db):
        for j,a in sorted(actions(l).items()):
            if a['question']!='PlayerWindowChooseOne' or a['idx']is None:continue
            blob=db.execute('select save from states where seq=?',(j,)).fetchone()[0]
            if b'c01109'not in blob or b'"Damage",3]'not in blob or b'08083'not in blob:continue
            x=public(blob)
            if x['act']!='c01109'or x['region']not in ('01113','01114')or x['clues']>=3 or x['here']<1:continue
            if x['actions']!=1 or x['health']!=2 or x['foes'] or '08083' not in x['play'] or any(k=='08083'for k,c,e in x['assets']):continue
            choice=x['region']+'#103Investigate'
            if choice not in x['menu']:continue
            return dict(t,seq=j,loc=x['region'],clues=x['clues'],here=x['here'],san=x['sanity'],cash=x['resources'],
                        cellarUnknown=x['rooms'][1]==-1,assets=x['assets'],copies=x['hand'].count('08083'),old=a['chosen'],
                        student=x['play']['08083'],search=x['menu'].index(choice))
def plan():
    deck=read(d/'冻结记录.json')['deckLibrarySha256']
    cases={}
    arms=['v17',*ARCH.keys()]
    for a in arms:
        folder=prior if a=='v17' else root.parent/('九经验黛西'+ARCH[a]+'训练')
        assert read(folder/'开发/冻结记录.json')['deckLibrarySha256']==deck
        src=list(fresh(a));assert len(src)==96
        with ThreadPoolExecutor(2)as ex:
            for v in ex.map(find,src):
                if v:cases.setdefault(v['seed'],v)
        print(a,len(cases),flush=True)
    # One menu per historical seed. Keep the known focal game separate.
    cases.pop(FOCAL,None)
    ordered=sorted(cases.values(),key=lambda v:(not v['cellarUnknown'],v['loc']!='01113',hashlib.sha256(str(v['seed']).encode()).digest()))
    sample=ordered[:12]
    save(d/'提前治疗选点.json',dict(total=len(arms)*96,arms=arms,possible=ordered,selected=sample))
    parts()
    print(len(sample),'pairs',Counter((v['loc'],v['cellarUnknown'])for v in sample))
def parts():
    data=read(d/'提前治疗选点.json')
    for name,points in [('提前治疗',data['selected']),('提前治疗补充',data['possible'][len(data['selected']):])]:
        if points:write(name,[[v['seed'],v['seq'],v[tag],tag,v['parent']] for v in points for tag in ['student','search']])
def verify():
    data=read(d/'提前治疗选点.json')
    records=read(d/'p2提前治疗核对.json')if data['selected']else []
    points=data['selected']
    extra=d/'p2提前治疗补充核对.json'
    if extra.exists():
        records+=read(extra)
        points=data['possible']
    assert len(records)==len(points)*2
    results=[]
    lines=['# 两血时提前出医学生的反例检查','',
        '在冻结后回看第七至十七轮共 1,056 个历史开局记录。每个原始种子只取第一次符合条件的选择。限定第二幕阁楼或地窖，黛西剩 2 血、1 次普通行动，线索未够且本地尚可调查，无缠身敌人、无在场医学生，调查与出医学生同时合法。单列 135669227，不放入这里的分母。','',
        f"另找到 {len(data['possible'])} 个种子，已复核 {len(points)} 个。首批 12 个，余下列为补充组。同档分别指定一个首步，其后均由 V18 自主续打。两条分支都只沿原随机序列。不同历史版本负责走到起点，结果不并入整局胜率。",'',
        '| 种子 | 步骤 | 地点 | 线索 | 医学生张数 | 历史版本原选 | 强制调查 | 强制医学生 |','|---:|---:|---|---:|---:|---|---|---|']
    dll=read(d/'冻结记录.json')['sha256']
    for v in points:
        s=v['seed'];j=v['seq'];q=d/v['parent'];a={}
        for tag in ['search','student']:
            u,=[z for z in records if z['seed']==s and z['test']==tag]
            assert u['root']==j and u['forced']==[v[tag]] and u['parentSha']==sha(q)
            assert u['dll']==dll and u['source']=='Recorded' and u['sha']==sha(d/u['file'])
            assert u['newSelection']==('08083'if tag=='student'else v['loc']+'#103Investigate')
            a[tag]=u
        l,b=a['search'],a['student']
        results.append(dict(seed=s,seq=j,transition=l['ending']+b['ending'],location=v['loc'],search=l['file'],student=b['file']))
        lines.append(f"| {s} | {j} | {'阁楼'if v['loc']=='01113'else'地窖'} | {v['clues']} | {v['copies']} | {v['old']} | [{l['ending']}]({l['file']}) | [{b['ending']}]({b['file']}) |")
    save(d/'提前治疗结果.json',results)
    if len(points)==len(data['possible'])==13:
        assert all(v['copies']==1 and not v['cellarUnknown']for v in points)
        counts=[Counter(t['transition'][k]for t in results)for k in (0,1)]
        assert counts==[{'胜':3,'败':7,'撤':3},{'胜':1,'败':7,'撤':5}]
        old=next(t for t in points if t['seed']==1381757951)
        p=d/'同档/p2-1381757951-4-old.zip'
        assert replay(p,65)[0][:66]==replay(d/old['parent'],65)[0][:66] and check(p,seq=4)['ending']=='胜'
        db,l=native(p)
        with closing(db):
            assert all('智慧古书' in actions(l)[i]['chosen'] for i in (65,66))
        lines+=['','## 这 13 对能说明什么','',
            '先调查 3 胜、7 败、3 撤。先出医学生 1 胜、7 败、5 撤。提前治疗救回两次撤退，同时有一胜转败、一胜转撤和一撤转败。所有样本都已揭示地窖，并且只持一张医学生。[135669227](更早分歧.md)尚未进入地窖，且持有两张。没有第二个严格匹配的例子可以估算这类提前治疗的收益。','',
            '1232843664 在地窖，已有华服与智慧古书，剩 2 资源。先调查后能用古书，下一轮打出死灵之书并回走廊。强制出医学生会花完资源，下一轮连续三次调查。574360916 同样剩 2 血、1 条线索，只有皱缩术在场，4 资源。先出医学生由被击败变为撤退。267101301 已经有两条线索，延后调查从胜变成撤。','',
            '表中只固定两种首步。以 [1381757951](同档/p2-1381757951-4-old.zip)为例，调查和医学生两条分支都败，V18 自主开局能到达该存档，在第 65 步出智慧古书并在第 66 步发动，随后获胜。']
    (d/'提前治疗.md').write_text('\n'.join(lines)+'\n',encoding='utf8')
    print('pairs',Counter(t['transition']for t in results))
if __name__=='__main__':{'plan':plan,'parts':parts,'verify':verify}[sys.argv[1]]()

