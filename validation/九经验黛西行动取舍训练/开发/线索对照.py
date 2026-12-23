"""Post-publication same-state follow-ups. Counts are by menu, not independent games."""
from 局面18 import *
def second():
    z=read(d/'线索停滞选点.json')
    rows=[];more=[]
    for t in z['games']:
        if t['seed']==647227008:continue
        seen=set()
        for a in t['choices']:
            if a['investigated']:continue
            first=a['round']not in seen
            seen.add(a['round'])
            if 'initial' in a:continue
            if first or '移动' in a['old']or t['seed']==1805361530:
                a['initial']=False;a['forced']=sorted([a['base'],a['search']])
                more.append(a)
                for k in a['forced']:rows.append([a['seed'],a['step'],k,'stall'+str(k),a['ref']])
    save(d/'线索补充选点.json',more)
    write('线索补充',rows)
    print('further starts',len(more),'runs',len(rows))
def verify():
    z=read(d/'线索停滞选点.json')
    rows=read(d/'v18线索停滞核对.json')+read(d/'v18线索补充核对.json')
    points=z['points']+read(d/'线索补充选点.json')
    assert len(rows)==sum(len(p['forced'])for p in points)
    cfg=read(d/'冻结记录.json')
    event=[];diff=[]
    lines=['# 差一条线索时的停顿','',
        '正式成绩封存后筛查 V18 中未见到祭司就被击败的 20 局。限定第二幕、黛西有 2 条线索、所在地点尚有线索、无缠身敌人、有普通行动且菜单可调查。同一次行动可能同时有追加行动。表中的窗口数不等于白白浪费的行动数。','',
        '| 种子 | 可调查窗口 | 选调查 | 选其他 |','|---:|---:|---:|---:|']
    for g in z['games']:
        if not g['choices']:continue
        n=len(g['choices']);c=sum(v['investigated']for v in g['choices'])
        lines.append(f"| {g['seed']} | {n} | {c} | {n-c} |")
    lines+=['','其余 13 局没有上述窗口。对出现其他选择的三局，取首次符合条件时的其他动作，并对长时间停留的两局补测各轮首个其他动作、部分折返与治疗时点。每处都在同一存档分别强制原项及调查一次，再交回冻结 V18。另补测少数同档可用的古书、医学生和移动。检查动作前全部状态、首步原生请求与后续轨迹。','',
            '| 种子 | 步 | 轮 | 血 / 理智 | 原选 | 原选结局 | 调查 | 调查后祭司伤害 | 其他单步 |',
            '|---:|---:|---:|---|---|---|---|---:|---|']
    for a in sorted(points,key=lambda v:(v['seed'],v['step'])):
        s=a['seed'];j=a['step'];p=d/a['ref']
        states,req=replay(p,j)
        variants={}
        for i in a['forced']:
            t,=[u for u in rows if u['seed']==s and u['root']==j and u['forced']==[i]]
            f=d/t['file']
            assert t['source']=='Recorded'and sha(f)==t['sha'] and sha(p)==t['parentSha']and t['dll']==cfg['sha256']
            branch,q=replay(f,j)
            assert states[:j+1]==branch[:j+1] and (req==q)==(i==a['base'])
            if i==a['base']and states!=branch:diff.append((s,j,t['ending']))
            if i!=a['base']:assert states[j+1]!=branch[j+1]
            variants[i]=dict(end=t['ending'],damage=t['damage'],hp=t['hp'],san=t['san'],round=t['round'],file=t['file'],
                             seen=t['appeared'],same=branch==states,code=t['newSelection'])
        b,c=variants[a['base']],variants[a['search']]
        label={'01031#1':'古书','08083':'医学生','01112#104Move':'回走廊'}
        alt='、'.join(f"[{label.get(v['code'],v['code'])} {v['end']}]({v['file']})"for i,v in variants.items()if i not in [a['base'],a['search']])
        event.append(dict(seed=s,seq=j,round=a['round'],before=a['old'],original=b,search=c,others=[v for i,v in variants.items()if i not in [a['base'],a['search']]]))
        lines.append(f"| {s} | {j} | {a['round']} | {a['hp']} / {a['san']} | {a['old']} | [{b['end']}]({b['file']}) | [{c['end']}]({c['file']}) | {c['damage']} | {alt or '—'} |")
    lines+=['',f"共 {len(points)} 个重打起点、{len(rows)} 条分支。完整复现原轨迹 {len(points)-len(diff)} 个。所有分支都是从已知败局追查可能的补救，重复使用同一个种子，不能换算胜率或合入正式成绩。"]
    save(d/'线索对照.json',dict(details=event,mismatch=diff))
    (d/'线索对照.md').write_text('\n'.join(lines)+'\n',encoding='utf8')
    print('mismatches',diff,'windows',len(event))
    print([(e['seed'],e['seq'],e['search']['end'],[a['end']for a in e['others']])for e in event if e['search']['end']!='败'or any(a['end']!='败' for a in e['others'])])
if __name__=='__main__':(second if sys.argv[1]=='plan'else verify)()

