"""Roll up decisions, paired outcomes and isolated single-click controls, after publication."""
from 局面18 import *
from math import comb
nf=root/'新种子'
labels=dict(won='胜',defeated='败',resigned='撤')
kinds=dict(hall='初次探路与古书',life='一血时治疗或移动',bank='保留资源回走廊',delay='推迟有风险的治疗')
def display(z):
    return ' / '.join(str(z.get(k,0))for k in ('胜','败','撤'))
def exchange(z):
    return dict(gain=z['败胜']+z['撤胜'],lost=z['胜撤']+z['胜败'],lostEscape=z['撤败'],save=z['败撤'])
def run():
    rows=read(nf/'两批合并-原生配对.json')['cases']
    ed=read(nf/'实装复算.json')
    controls=read(nf/'单步归因.json')
    history={t['seed']:t for t in controls['value']}
    events=ed['events']
    by=defaultdict(list)
    for e in events:by[e['seed']].append(e)
    def end(c,a):return labels[c['groups'][a]['category']]
    def pair(c):return end(c,'v17')+end(c,'v18')
    assert len(rows)==len(set(c['seed']for c in rows))==96
    lines=['# 实战改选与整局结局','',
           '| 批次 | 局对 | V17 胜 / 败 / 撤 | V18 胜 / 败 / 撤 | 增胜 | 丢胜 | 撤转败 | 败转撤 |',
           '|---|---:|---|---|---:|---:|---:|---:|']
    metrics={}
    for batch in list(dict.fromkeys(t['batch']for t in rows))+['合计']:
        z=[c for c in rows if batch=='合计' or c['batch']==batch]
        a=Counter(end(t,'v17')for t in z);b=Counter(end(t,'v18')for t in z)
        effects=Counter(pair(t)for t in z)
        groups={arm:Counter(t['groups'][arm]['priest']['category'] for t in z if end(t,arm)=='败') for arm in ('v17','v18')}
        stats=exchange(effects)
        metrics[batch]=dict(n=len(z),base=a,model=b,effects=effects,defeats=groups,**stats)
        lines.append(f"| {batch} | {len(z)} | {display(a)} | {display(b)} | {stats['gain']} | {stats['lost']} | {stats['lostEscape']} | {stats['save']} |")
    first={t['seed']:t for t in events if t['first']}
    assert set(first)==set(history) and len(first)==ed['summary']['changedGames']
    lines+=['','## 每类选择的覆盖范围','',
            '按实际菜单计数，一次三选一计一个菜单。保留资源、延后治疗与图标充足时的地窖优先属于策略规则。图标规则接受模型否决，单列为规则干预。首次改选后的整局变化也包含该局后续的模型干预。单改首步的两条分支都用 V17 自主收尾。','',
            '| 类型 | 适用局数 | 菜单数 | 实际选用局数 | 提交次数 | 首改局数 | 首改局净胜 | 原撤转败 | 单改首步净胜 |',
            '|---|---:|---:|---:|---:|---:|---:|---:|---:|']
    split={}
    for k,label in kinds.items():
        tested=[t for t in events if t['family']==k]
        chosen=[t for t in tested if t['changed']]
        idx=[t['seed']for t in chosen if t['first']]
        trans=Counter(labels[first[s]['oldEnd']]+labels[first[s]['newEnd']]for s in idx)
        solo=Counter(''.join(t['ending']for t in history[s]['branches'])for s in idx)
        net=lambda c:exchange(c)['gain']-exchange(c)['lost']
        count=[len(set(t['seed']for t in tested)),len(tested),len(set(t['seed']for t in chosen)),len(chosen),len(idx),net(trans),trans['撤败'],net(solo)]
        lines.append(f"| {label} | "+' | '.join(map(str,count))+' |')
        split[k]=dict(scored=count[0],scores=count[1],used=count[2],submissions=count[3],first=count[4],end=trans,single=solo)
    lines+=['','## 每个首次改选与后续结局','',
            '| 种子 | 改选次数 | 第一次改选 | 估计分差 | 支持改选的模型数 | V17 → V18 | 只改首步 |','|---:|---:|---|---|---:|---|---|']
    records=[]
    for c in rows:
        s=c['seed'];t=first.get(s)
        if not t:
            assert pair(c)[0]==pair(c)[1]
            continue
        i,j=(t['slots'].index(t[k]) for k in ('submitted','base'))
        gap=f"{t['gain']:+.3f}" if t['learned']else '规则'
        support=f"{t['support']}/96" if t['learned']else '—'
        h=history[s];a,b=h['branches'];arm=c['batch']
        freq=sum(x['changed'] for x in by[s])
        records.append(dict(seed=s,kind=t['kind'],changes=freq,first=t['seq'],pair=pair(c),solo=a['ending']+b['ending'],
                            stable=a['identical'],reproduced=b['identical']))
        lines.append(f"| [{s}]({arm}/v18/留出/v18/01002/{s}.zip) | {freq} | {t['seq']}，{t['original']} → {t['chosen']} | {gap} | {support} | {pair(c)[0]} → {pair(c)[1]} | {a['ending']} → {b['ending']} |")
    lines+=['','实际对局与首步回放独立统计。首步的原选与改选分支都核对提交和下一状态，重启后续行动可能变化。各局完整轨迹核对见[单步归因](单步归因.md)。']
    assert ed['summary']['submitted']==sum(x['changes']for x in records)
    save(nf/'整局归因.json',dict(metrics=metrics,action=split,changes=records,summary=ed['summary'],significance=controls['paired']))
    (nf/'整局归因.md').write_text('\n'.join(lines)+'\n',encoding='utf8')
    print(metrics['合计'],ed['summary'],Counter(x['pair'] for x in records),Counter(x['solo'] for x in records))
if __name__=='__main__':run()
