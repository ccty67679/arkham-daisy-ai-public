"""Verify whether a successful intervention is reached autonomously from the original opening."""
from 局面18 import *
def scan(arm):
    def load(group):return read(d/(arm+group+'对照.json'))['records']
    opens={t['seed']:t for name in ('旧局','上轮开局','额外开局')for t in load(name)if t['start']==4}
    forced=read(d/'定向复盘.json')
    pairs=read(d/'v17补充装备核对.json')
    direct=load('关键窗口')+load('补充旧局')
    minSeq={s:min(t['start']for t in direct if t['seed']==s)for s in {t['seed']for t in direct}}
    records=[]
    for t in direct:
        s=t['seed'];j=t['start'];full=opens[s]
        base=d/t['ref'];user=d/t['file']
        ref,a=replay(base,j);actual,b=replay(user,j)
        assert ref[:j+1]==actual[:j+1]
        y,_=replay(d/full['ref'],4);z,_=replay(d/full['file'],4)
        same0=y[:j+1]==ref[:j+1];same1=z[:j+1]==ref[:j+1]
        v=dict(seed=s,start=j,first=t['first'],direct=t['old']+t['new'],opening=full['old']+full['new'],
               openStep=full['first'],sameBase=y==ref,sameP1=z==actual,baseReached=same0,candidateReached=same1,
               earliest=j==minSeq[s],file=t['file'],openingFile=full['file'])
        if t['first']:
            k=t['first']
            _,req=replay(user,k)
            hits=[]
            for u in forced:
                if u['seed']!=s or u['step']!=k:continue
                tr,h=replay(d/u['file'],k)
                if h==req:
                    assert tr[:k+2]==actual[:k+2]
                    hits.append((u['file'],u['end'],tr==actual))
            assert len(hits)==1,(s,j,hits)
            v.update(forced=hits[0][0],singleEnd=hits[0][1],singleMatch=hits[0][2])
        else:assert actual==ref and a==b
        records.append(v)
    lines=['# 从换牌前复核关键存档','',
           '两版从相同的换牌前存档各自选择，另在局中存档各复测一次。表中每行的两个结局按 V17、候选版排序。到达要求此前所有公共和内部状态一致，比较时只统一游戏与玩家的随机标识。','',
           '| 种子 | 起点 | V17 到达 | 候选到达 | 从局中重打 | 换牌前重打 | 从换牌前首改 | 仅改首步复现全程 |',
           '|---:|---:|---|---|---|---|---:|---|']
    for v in records:
        yes=lambda b:'是' if b else '否'
        f=yes(v['singleMatch'])if v['first']else '无改选'
        lines.append(f"| [{v['seed']}]({v['openingFile']}) | [{v['start']}]({v['file']}) | {yes(v['baseReached'])} | {yes(v['candidateReached'])} | {' → '.join(v['direct'])} | {' → '.join(v['opening'])} | {v['openStep'] or '—'} | {f} |")
    lines+=['','同一种子只按最早的局中起点核对一次结局。较晚的起点保留了原路线当时的局势。所有旧局均不计入新种子统计。','',
            '1352835438 第 86 步，若强制[深渊典籍]('+next(t['file']for t in pairs if t['seed']==1352835438 and t['test']=='equip')+')能撤，强制[移动]('+next(t['file']for t in pairs if t['seed']==1352835438 and t['test']=='movecmp')+')被击败。两版自主接手都出《医学教科书》并一血撤退。']
    out=d/(arm+'到达复核')
    save(out.with_suffix('.json'),records)
    out.with_suffix('.md').write_text('\n'.join(lines)+'\n',encoding='utf8')
    print('direct-start checks',len(records),'opening controls',len(opens),'single step',Counter(v.get('singleMatch')for v in records))
    print([(v['seed'],v['start'],v['sameBase'],v['sameP1'],v['opening'])for v in records if v['earliest'] and not (v['sameBase']and v['sameP1'])])
if __name__=='__main__':scan(sys.argv[1])

