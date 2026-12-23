from 局面18 import *
def plan():
    legacy=[]
    for a in read(pd/'p1旧局核对.json'):
        s=a['seed'];j=a['root']
        p=pd/a['file']
        assert a['dll']==V17 and a['source']=='Recorded'and sha(p)==a['sha']
        legacy.append([s,j,'','old',rel(p)])
    assert len(legacy)==58
    for t in read(pd/'五局全程.json'):
        legacy.append([t['seed'],4,'','old',rel(pd/t['newFile'])])
    for k in (1695855995,):
        legacy.append([k,4,'','old',rel(pd/f'同档/v17-{k}-4-hstart.zip')])
    ctrls={t['seed']:t['file']for t in read(d/'v17原版自主核对.json')}
    for u in read(d/'v17定向复盘核对.json'):
        ctrls.setdefault(u['seed'],u['parent'])
    direct={}
    for g in ('定向复盘','后续复测'):
        for z in read(d/('v17'+g+'核对.json')):
            s=z['seed'];j=z['root']
            ref=ctrls[s]
            if (s,j)in direct:continue
            assert replay(d/ref,j)[0][:j+1]==replay(d/z['parent'],j)[0][:j+1]
            assert check(d/ref,seq=None if '新种子/'in ref else j)['dll']==V17
            direct[s,j]=[s,j,'','direct',ref]
    prev=[[t['seed'],4,'','prior',rel(p)]for p,t in fresh('v17')]
    assert len(legacy)==64 and len(prev)==96 and len(direct)==13
    write('旧局',legacy);write('关键窗口',list(direct.values()));write('上轮开局',prev)
    print('starts',len(direct),len(legacy),len(prev))
def audit(arm,name):
    events=read(d/f'{arm}{name}评分.json')['events']
    rows=[];problems=[];div=[]
    for t in read(d/f'{arm}{name}核对.json'):
        s=t['seed'];j=t['root'];p=d/t['file'];q=d/t['parent']
        z=[a for a in events if a['seed']==s and a['root']==j]
        changes=[a for a in z if a['changed']];first=changes[0]['seq']if changes else None
        assert t['source']=='Recorded' and t['forced']==[] and sha(p)==t['sha']and sha(q)==t['parentSha']
        old=check(q,seq=None if '新种子/' in t['parent']else j)
        assert old['dll']==V17 and old['source']=='Recorded'
        x,l=native(q);y,h=native(p);prev=actions(l);current=actions(h)
        with closing(x),closing(y):
            cutoff=first or 100000
            for sql in ['select seq,save from states where seq<=? order by seq',
                        'select expected_seq,committed_seq,payload_hash from requests where expected_seq<? order by expected_seq']:
                a,b=[db.execute(sql,(cutoff,)).fetchall()for db in (x,y)]
                if a!=b:div.append([s,j,sql.split()[1],next((i for i,(u,v)in enumerate(zip(a,b))if u!=v),min(len(a),len(b)))])
            if first:
                assert changes[0]['base']==prev[first]['idx'] and changes[0]['submitted']==current[first]['idx'],(s,j,first)
            if s==1488450891:
                assert '否决存在'in current[73]['chosen'] and '取消2点伤害'in current[74]['chosen'] and '跳过'in current[75]['chosen']
                def held(k):return point(y.execute('select save from states where seq=?',(k,)).fetchone()[0])['hand'].count('05032')
                assert held(73)==2 and held(77)==1
        end=old['ending']+t['ending']
        if end in ('胜败','胜撤','撤败'):problems.append([s,j,end])
        if s==1788753900 and (end[-1]!='撤'or t['damage']<2):problems.append([s,j,'打伤后撤'])
        if s in (886556781,1932017664) and (end[-1]!='撤'or t['hp']!=1):problems.append([s,j,'一血撤退'])
        if s==1229668680 and end[-1]=='撤'and (t['hp']!=1 or t['damage']<3):problems.append([s,j,'三伤撤退'])
        step=first or j
        rows.append(dict(seed=s,start=j,old=end[0],new=end[1],hp=t['hp'],san=t['san'],damage=t['damage'],first=first,
                    before=prev.get(step,{}).get('chosen'),action=current.get(step,{}).get('chosen'),changes=len(changes),
                    scored=len(z),file=t['file'],ref=t['parent']))
    summary=dict(n=len(rows),old=Counter(t['old']for t in rows),ends=Counter(t['new']for t in rows),
                 transitions=Counter(t['old']+t['new']for t in rows),changed=sum(t['changes']>0 for t in rows),edits=sum(t['changes']for t in rows))
    assert not div,div
    save(d/(arm+name+'对照.json'),dict(summary=summary,regressions=problems,divergences=div,records=rows))
    lines=['# '+name+'自主回归','',
           '两版均由真实存档自主出牌。对照为冻结 V17。有改选时展示第一次改选。其余行中关键窗口展示起点选择。','',
           '| 种子 | 起点 | V17 | 候选 | 生命 / 理智 | 祭司受伤 | 步骤 | 原选 | 候选动作 |','|---:|---:|---|---|---|---:|---|---|---|']
    for t in rows:
        show=t['first'] or name=='关键窗口'
        lines.append(f"| [{t['seed']}]({t['file']}) | {t['start']} | {t['old']} | {t['new']} | {t['hp']} / {t['san']} | {t['damage']} | {t['first'] or '—'} | {t['before'] if show else '—'} | {t['action'] if show else '相同'} |")
    (d/(arm+name+'对照.md')).write_text('\n'.join(lines)+'\n',encoding='utf8')
    print(arm,name,summary,problems,div,flush=True)
if __name__=='__main__':plan() if sys.argv[1]=='plan'else audit(*sys.argv[1:])

