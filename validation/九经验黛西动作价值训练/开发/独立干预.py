"""Post-registration replication only. Do not alter the published results or weights."""
from 窗口 import *
from collections import Counter
import os,csv,uuid
nf=here.parent/'新种子'
def archive(case,arm):
    path=nf/case['batch']/arm/'留出'/arm/'01002'/f"{case['seed']}.zip"
    assert hashlib.sha256(path.read_bytes()).hexdigest().upper()==case['groups'][arm]['auditInput']['archiveSha256'].upper()
    return path
def data():
    cases={r['seed']:r for r in read(nf/'两批合并-原生配对.json')['cases']}
    first={r['seed']:r for r in read(nf/'实装复算.json')['events'] if r['first']}
    errors=[]
    for s,c in cases.items():
        for arm,g in c['groups'].items():
            t=g['technical']
            if t['launcherReportedError'] or t['verification']!='uninterrupted':
                errors.append((s,arm,t))
    return cases,first,errors
def plan():
    cases,first,errors=data()
    def write(label,rows):
        if not rows:return
        with (here/(label+'.csv')).open('w',encoding='utf-8-sig',newline='') as stream:
            w=csv.writer(stream);w.writerow(['seed','seq','option','test','parent']);w.writerows(rows)
    rows=[]
    for s,t in first.items():
        c=cases[s];p=archive(c,'v11')
        for tag,key in [('nativebase','base'),('nativerank','submitted')]:
            rows.append([s,t['seq'],int(t[key][1:])-1,tag,os.path.relpath(p,here).replace(chr(92),'/')])
    write('独立首改',rows)
    for arm in ('v11','v12'):
        write('异常重打'+arm,[[s,4,'','recheck',os.path.relpath(archive(cases[s],arm),here).replace(chr(92),'/')] for s,a,t in errors if a==arm])
    print('Post hoc first choices',len(first),'technical',[(s,a) for s,a,_ in errors])
def replay(p,i):
    db,_=native(p)
    with closing(db):
        rows=db.execute('select seq,save from states order by seq').fetchall()
        request=db.execute('select payload_hash from requests where expected_seq=? and committed_seq=?',(i,i+1)).fetchone()
    last=json.loads(rows[-1][1]);gid=last['gameId'];player,=last['snapshot']['game']['gamePlayers']
    assert str(uuid.UUID(gid))==gid and str(uuid.UUID(player))==player
    ident=[(n,b.replace(gid.encode(),b'GAME').replace(player.encode(),b'PLAYER')) for n,b in rows]
    return ident,request
def verify():
    cases,first,errors=data();records=[];incident=[]
    def branch(r):
        p=here/r['file']
        assert hashlib.sha256(p.read_bytes()).hexdigest().upper()==r['sha'] and len(r['verified'])==4 and r['source']=='Recorded'
        db,log=native(p)
        with closing(db):
            if r['forced']:
                assert r['root'] not in actions(log), ('AI took the forced turn',p)
        return p
    if first:
        pairs=read(here/'v11独立首改核对.json')
        repeat=read(here/'重载/复核.json')
        rerun={t['file']:dict(t,file=str(Path('重载')/t['file'])) for t in repeat if t['file'].endswith(('nativebase.zip','nativerank.zip'))}
        assert set(rerun).issubset(t['file'] for t in pairs)
        pairs=[rerun.get(t['file'],t) for t in pairs]
        assert len(pairs)==2*len(first)
        for s,t in first.items():
            i=t['seq'];c=cases[s]
            a,b=[next(z for z in pairs if z['seed']==s and z['file'].endswith(tag+'.zip')) for tag in ('nativebase','nativerank')]
            assert a['root']==b['root']==i and a['parentSha']==b['parentSha'] and a['verified']==b['verified']
            assert a['forced']==[int(t['base'][1:])-1] and b['forced']==[int(t['submitted'][1:])-1]
            x,p0=replay(archive(c,'v11'),i);y,p1=replay(archive(c,'v12'),i)
            old,op=replay(branch(a),i);new,np=replay(branch(b),i)
            assert all(r[:i+1]==x[:i+1] for r in (y,old,new))
            assert op==p0 and np!=op and new[i+1]==y[i+1] and old[i+1]==x[i+1]
            records.append(dict(seed=s,seq=i,baseline=t['oldEnd'],candidate=t['newEnd'],firstV11=a['ending'],firstV12=b['ending'],
               sameBase=old==x,sameCandidate=new==y,action=t['name'],original=t['original'],nativeNextState=True,
               originalPayload=op[0],changedPayload=np[0],hp=b['hp'],san=b['san'],damage=b['damage'],
               sourceBase=a['file'],sourceRank=b['file'],originalSha=a['sha'],changedSha=b['sha']))
    for s,a,t in errors:
        r=next(k for k in read(here/(a+'异常重打'+a+'核对.json')) if k['seed']==s)
        assert r['forced']==[] and r['root']==4
        path=archive(cases[s],a)
        x,_=replay(path,4);y,_=replay(branch(r),4)
        incident.append(dict(seed=s,arm=a,original=cases[s]['groups'][a]['category'],recheck=r['ending'],same=x==y,
                             recorded=len(x),replayed=len(y),issue=t))
    save=dict(interventions=records,technical=incident)
    (nf/'独立首改复查.json').write_text(json.dumps(save,ensure_ascii=False,indent=1),encoding='utf8')
    lines=['# 揭盲后复核首个改选','',
        '从正式 V11 局的同一存档分别强制原选项和模型选项各一次，随后都由 V11 自主行动。先核对四张历史表与首步结算状态，再比较完整轨迹。只统一对局与玩家 UUID。分支验证不改动 192 场原始结局。','',
        '| 种子 | 首次变化 | V11 / V12 正式结局 | 仅改一步的两条分支 | 原分支全程相同 | 改选分支与 V12 全程相同 |','|---:|---|---|---|---|---|']
    yn=lambda b:'是' if b else '否'
    for r in records:
        lines.append(f"| {r['seed']} | {r['seq']} 步 {r['original']} → {r['action']} | {r['baseline']} / {r['candidate']} | {r['firstV11']} / {r['firstV12']} | {yn(r['sameBase'])} | {yn(r['sameCandidate'])} |")
    lines+=['','复查发现，部分分支在脚本请求后仍由托管 AI 选择了首步。1676470644、1592565284 和 334904691 两条分支都延长测试入口等待后重做，保留初次日志和复测证据。以上仅使用原生请求及下一状态已核对的分支。','','## 启动器与结算复查','']
    if not incident:lines.append('没有需要单独重放的启动器异常。')
    for r in incident:
        lines.append(f"- {r['arm'].upper()} 的 {r['seed']} 从换牌前重打，正式结局 {r['original']}，复测 {r['recheck']}，状态轨迹一致为{yn(r['same'])}。")
    (nf/'独立首改复查.md').write_text('\n'.join(lines)+'\n',encoding='utf-8')
    print('First choices',Counter((t['sameBase'],t['sameCandidate']) for t in records),'incidents',[(r['seed'],r['same']) for r in incident])
if __name__=='__main__':(plan if sys.argv[1]=='plan' else verify)()
