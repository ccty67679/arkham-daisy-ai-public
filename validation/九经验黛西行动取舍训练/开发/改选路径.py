"""Summarize observed decisions, clue timing and losses separately from the formal primary endpoint."""
from 局面18 import *
def trajectory(p,j):
    db,log=native(p)
    turns=[];first={};high=0
    with closing(db):
        for i,t in sorted(actions(log).items()):
            if i<j or t['idx']is None:continue
            kind=t['question'];name=t['chosen']
            if kind!='PlayerWindowChooseOne' and not name.startswith(('投入','打出','取消','治疗','撤退')):continue
            b=db.execute('select save from states where seq=?',(i,)).fetchone()[0]
            x=public(b)
            if kind=='PlayerWindowChooseOne':
                high=max(high,x['clues'])
                for target in [2,3]:
                    if x['clues']>=target:first.setdefault(str(target),[x['round'],i])
            turns.append(dict(seq=i,action=name,menu=kind,round=x['round'],health=x['health'],sanity=x['sanity'],cash=x['resources'],
                              clues=x['clues'],region=x['region'],ordinary=x['actions'],free=not x['used'],publicAssets=x['assets']))
    return dict(initial=turns[0],first=first,highest=high,turns=turns)
def run():
    doc=read(nf/'实装复算.json')
    evidence=read(nf/'两批合并-原生配对.json')
    history={u['seed']:u for u in read(nf/'单步归因.json')['value']}
    changes={e['seed']:e for e in doc['events']if e['first']}
    out=[];lines=['# 改选后实际走法','',
       '两边均从正常开局实测。展示首次分歧后最多 10 个普通行动或出牌、投入窗口。括号标注下一次行动选择时能看到两条线索的轮次与步骤，线索若在窗口前花掉则无法显示。完整记录见[逐步数据](改选路径.json)。']
    for u in evidence['cases']:
        s=u['seed']
        if s not in changes:continue
        e=changes[s];t=history[s];j=e['seq']
        row=dict(seed=s,step=j,gate=e['gate'],old=t['origEnd'],new=t['newEnd'],kind=e['kind'],sides={})
        lines+=['',f"## {s} 第 {j} 步，{t['origEnd']} → {t['newEnd']}",'']
        for a in ('v17','v18'):
            p=nf/u['batch']/a/'留出'/a/'01002'/f'{s}.zip'
            assert sha(p)==u['groups'][a]['auditInput']['archiveSha256'].upper()
            tr=trajectory(p,j)
            assert tr['initial']['seq']==j
            row['sides'][a]=tr
            suffix=tr['first'].get('2')
            label=f"第 {suffix[0]} 轮第 {suffix[1]} 步已有两条线索" if suffix else "后续行动窗口未记录到两条线索"
            moves=' → '.join(str(z['seq'])+' '+z['action']for z in tr['turns'][:10])
            lines.append(f"- [{a.upper()}]({p.relative_to(nf).as_posix()}) {moves} （{label}）")
        out.append(row)
    assert len(out)==doc['summary']['changedGames']
    save(nf/'改选路径.json',out)
    (nf/'改选路径.md').write_text('\n'.join(lines)+'\n',encoding='utf8')
    print('traced',len(out),Counter((t['gate'],t['old']+t['new'])for t in out))
if __name__=='__main__':run()

