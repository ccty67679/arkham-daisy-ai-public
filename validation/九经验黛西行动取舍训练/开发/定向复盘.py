"""Replay analysis with first-token chances computed from counts only."""
from 局面18 import *
NAMES={'01112#104Move':'回走廊','01113#104Move':'去阁楼','01114#104Move':'去地窖','01115#104Move':'去客厅',
 '01031':'智慧古书','01035':'医学教科书','01035#1':'尝试治疗','02272':'华服','08083':'医学生',
 '01114#103Investigate':'调查地窖','01116#100Fight':'普通攻击','01116#101Evade':'躲避祭司',
 '07159#1Fight':'深渊典籍攻击','01060#1Fight':'皱缩术攻击','60233':'死灵之书'}
def chances(p,j):
    db,l=native(p)
    with closing(db):
        b,=db.execute('select save from states where seq=?',(j,)).fetchone()
        _,e,_,_=snap(b)
        assert not e['enemies'] and not any(code(z)=='01009' for z in e['assets'].values())
        bag=dict(db.execute("""select json_extract(t.value,'$.chaosTokenFace'),count(*)
         from states s, json_each(cast(s.save as text),'$.snapshot.game.gameMode.That.chaosBag.chaosTokens') t
         where s.seq=? group by 1""",(j,)))
        # Standard difficulty, no Ghouls at this location, no curse or sign replacement.
        mods=dict(PlusOne=1,Zero=0,ElderSign=0,MinusOne=-1,Cultist=-1,Skull=0,MinusTwo=-2,Tablet=-2,MinusThree=-3,MinusFour=-4,AutoFail=None)
        assert bag.keys()==mods.keys() and sum(bag.values())==16
        return dict(bag=bag,first={str(z):sum(bag[k]for k,v in mods.items() if v is not None and z+v>=0) for z in (1,3,4,5)})
def review():
    results=[];probs={}
    controls={t['seed']:t for t in read(d/'v17原版自主核对.json')}
    lines=['# 十个开局的同档补测','','每一行来自一次指定首步的回放。后续全部由冻结 V17 自主出牌。同一个种子的不同起点不能累加为独立胜场。']
    for group in ('定向复盘','后续复测'):
        lines+=['','## '+group,'','| 种子 | 步 | 只改这一项 | 结局 | 生命 / 理智 | 祭司受伤 | 结束轮 |','|---:|---:|---|---|---|---:|---:|']
        groupRows=read(d/('v17'+group+'核对.json'))
        if group=='定向复盘':
            groupRows += [v for v in read(d/'v17补充装备核对.json') if v['seed']==135669227]
        for row in groupRows:
            s,j=row['seed'],row['root']
            ref=d/row['parent'];p=d/row['file']
            assert row['source']=='Recorded'and row['dll']==V17 and row['parentSha']==sha(ref) and row['sha']==sha(p)
            assert len(row['verified'])==4 and len(row['forced'])==1
            x=public(frame(ref,j))
            label='深渊典籍' if row['newSelection']=='07159' else NAMES.get(row['newSelection'],row['newSelection'])
            if row['newSelection']=='01036':
                # Use the printed card name from the loaded hand instead of guessing the locale.
                label='手牌 01036'
            if (s,j)in ((1934266735,38),(1934266735,48),(732055306,17),(1695855995,19)):
                probs[str(s)+'-'+str(j)]=chances(ref,j)
            u,r=replay(ref,j);v,z=replay(p,j)
            assert u[:j+1]==v[:j+1]
            if s in controls:
                a=controls[s]
                assert a['parentSha']==sha(ref) and a['source']=='Recorded' and a['dll']==V17
                u,r=replay(d/a['file'],j)
            if z==r:assert u==v,(s,j)
            lines.append(f"| {s} | {j} | [{label}]({row['file']}) | {row['ending']} | {row['hp']} / {row['san']} | {row['damage']} | {row['round']} |")
            results.append(dict(seed=s,step=j,choice=label,end=row['ending'],file=row['file'],same=u==v))
    lines+=['','## 检定与时机','',
        '1934266735 第 38 步还剩 1 血，场上有华服。两次 5 对 2 的治疗都抽到 −4，华服第一次承伤后离场。第 48 步再治有直接被击败的风险。此时调查地窖仍有普通行动和典籍行动可供后续使用。保留第 38 步的选择，仅改第 48 步，随后第 53 步再治，最终给祭司造成 1 伤并一血撤退。第 38 步就改调查也可以撤。','',
        '1471965521 第 58 步直接回走廊，第 63 步即使改用皱缩术、普通攻击、躲避或进客厅也没有脱身。原线投入洞察力后第 69 步抽到石板，第 70 步受到第 5 点伤害。先用医学生则能保留攻击手段并恢复生命。135669227 只有皱缩术已经就绪，另有多张防御牌可留用，花掉最后 2 资源出医学生反而失去一血撤退。','',
        '732055306 与 1695855995 的地窖分支都将允诺力量投入首次调查。前者上阁楼后在第 30 步无论出两本书中的哪一本、还是直接回走廊，三条支线都没能击杀。1695855995 先走地窖则能在下一轮拿到两条线索并回到走廊。','',
        '四个指定起点的公开袋均为 16 枚，没有诅咒、场上食尸鬼或替换旧印的弱点。按标准难度计算，不计其他效果时，5 对 2 的治疗有 14 枚能通过，5 对 4 的调查有 10 枚，投入 4 图标后 9 对 4 有 15 枚。这里仅说明首抽过检的机会。投入后诅咒会改变后续袋子，检定成功也不能保证存活。见[无序计数](公开首抽.json)。']
    assert len(results)==41 and len(probs)==4
    assert all(sum(t['same'] for t in results if (t['seed'],t['step'])==key)==1 for key in set((t['seed'],t['step'])for t in results))
    lines+=['','四个起点来自更早版本的存档，另用 V17 不指定首步自主重打。338281287 的 V10 原轨迹从第 94 步起与 V17 不同。表中只用 V17 接手后的回放作对照。135669227 的 V17 原选是出深渊典籍，最终被击败。回走廊能撤是同档对照，不能当作原选。']
    for t in probs.values():assert t['first']=={'1':10,'3':14,'4':15,'5':15}
    save(d/'公开首抽.json',probs);save(d/'定向复盘.json',results)
    (d/'定向复盘.md').write_text('\n'.join(lines)+'\n',encoding='utf8')
    print('verified',len(results),'originals matched',sum(t['same'] for t in results))
if __name__=='__main__':review()

