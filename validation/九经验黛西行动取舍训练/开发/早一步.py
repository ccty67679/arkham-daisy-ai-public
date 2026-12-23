"""Post-freeze diagnosis of a missed one-HP window. No changes to policy or fresh seeds."""
from 局面18 import *
def case():
    cfg=read(d/'冻结记录.json')
    assert cfg['pilot']=='p2' and read(d/'试版/p2/冻结记录.json')['sha256']==cfg['sha256']
    p=d/'同档/v17-135669227-4-reopen.zip'
    older=next(t for t in read(d/'v17原版自主核对.json')if t['seed']==135669227)
    pref=d/older['parent']
    assert replay(pref,30)[0][:31]==replay(p,30)[0][:31]
    assert read(pref.with_suffix('.json'))['forced']==[4]
    x=public(frame(p,30))
    assert x['health']==2 and x['here']==1 and x['clues']==1 and not x['used']and x['actions']==1
    moves={2:'08083',4:'01031',6:'01113#103Investigate',7:'01112#104Move'}
    assert all(x['menu'][i]==u for i,u in moves.items())
    return p,older,moves
def plan():
    p,_,moves=case()
    write('更早分歧',[[135669227,30,i,'early'+str(i),rel(p)]for i in moves])
def verify():
    p,old,moves=case()
    labels=['医学生','智慧古书','调查阁楼','回走廊']
    diary=[];controls={}
    for arm in ['v17','p2']:
        team=read(d/(arm+'更早分歧核对.json'))
        assert len(team)==4
        base=d/f'同档/{arm}-135669227-4-reopen.zip'
        full,_=replay(base,30)
        oldpath,_=replay(d/old['file'],77)
        ref,_=replay(d/('同档/'+arm+'-135669227-77-'+('baseline'if arm=='v17'else'direct')+'.zip'),77)
        line=[]
        for i,name in zip(moves,labels):
            t,=[t for t in team if t['forced']==[i]]
            z=d/t['file']
            assert t['source']=='Recorded'and t['parentSha']==sha(p)and t['sha']==sha(z)
            states,req=replay(z,30)
            assert states[:31]==full[:31]and req
            if i==6:assert full==states
            hit=states[:78]==oldpath[:78]
            if hit:assert states==ref
            if arm=='v17':controls[i]=states
            j=next((k-1 for k,(u,v)in enumerate(zip(controls[i],states))if u!=v),None)
            db,log=native(z)
            with closing(db):
                follow=[(k,t['chosen']) for k,t in sorted(actions(log).items())if k>30 and t['question']=='PlayerWindowChooseOne']
            line.append(dict(arm=arm,choice=name,idx=i,firstDifferent=j,matched77=hit,ending=t['ending'],damage=t['damage'],hp=t['hp'],san=t['san'],file=t['file'],actions=follow))
        diary+=line
    save(d/'更早分歧.json',diary)
    lines=['# 135669227 真正走到的第 30 步','',
           '冻结后对历史种子的额外诊断。两版自主开局都在第 30 步选择调查。旧版留存的第 77 步来自第 30 步先出古书的一条支线。这里用同一个行动前存档，四种首步之后分别交给 V17 和冻结的 V18。只核查当前随机序列。','',
           '当时在阁楼，2 血、8 理智、3 资源、1 条线索，阁楼尚有 1 条线索。普通行动只余 1 次，典籍行动仍可用。场上皱缩术还有 4 充能，手中有两张医学生。','',
           '| 首步 | 接手版本 | 重现第 77 步 | 结局 | 血 / 理智 | 祭司受伤 | 下一次行动窗口 |','|---|---|---|---|---|---:|---|']
    for t in diary:
        lines.append(f"| [{t['choice']}]({t['file']}) | {'V18'if t['arm']=='p2'else'V17'} | {'是' if t['matched77']else'否'} | {t['ending']} | {t['hp']} / {t['san']} | {t['damage']} | {t['actions'][0][1] if t['actions'] else '—'} |")
    lines+=['','两条调查分支均核对完整原轨迹。分支没有加入训练或新种子成绩。[后续动作](更早分歧.json)保留两个版本对相同首步首次出现不同后续动作的步骤。']
    p2={t['idx']:t for t in diary if t['arm']=='p2'}
    with closing(native(d/p2[2]['file'])[0]) as db:
        def hp(j):
            return public(db.execute('select save from states where seq=?',(j,)).fetchone()[0])['health']
        assert [hp(j)for j in (35,44,48,60)]==[3,3,3,4]
    db,l=native(d/p2[2]['file'])
    with closing(db):assert '给医学生分配伤害' in actions(l)[47]['chosen']
    lines+=['','先出医学生恢复至 3 血。第 44 步进地窖，第 47 步将 1 伤分给医学生，黛西仍有 3 血。第 56 步再出第二张，第 60 步有 4 血。先调查在第 39 步就进地窖，进场后只剩 1 血。两条路线的抽取和后续出牌时机都不同，不能把最终胜负全部归于这一点伤害。']
    (d/'更早分歧.md').write_text('\n'.join(lines)+'\n',encoding='utf8')
    print([(t['arm'],t['choice'],t['matched77'],t['firstDifferent'],t['ending']) for t in diary])
if __name__=='__main__':(plan if sys.argv[1]=='plan'else verify)()

