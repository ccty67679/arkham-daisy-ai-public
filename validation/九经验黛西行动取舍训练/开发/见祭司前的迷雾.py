"""One control per round for the remaining defeated game that did reach the priest."""
from 局面18 import *
def starts():
    data=read(d/'迷雾核查.json')
    groups={t['seed'] for t in data['events']if t['fog'] and t['result']=='defeated' and t['priest']!='notSeen'}
    out=[]
    for c in read(nf/'两批合并-原生配对.json')['cases']:
        s=c['seed']
        if s not in groups:continue
        path=nf/c['batch']/'v18/留出/v18/01002'/f'{s}.zip'
        seen=set()
        for t in data['events']:
            if t['seed']!=s or not t['fog']or t['invest']or t['round']in seen:continue
            seen.add(t['round']);j=t['seq']
            x=public(frame(path,j))
            db,l=native(path)
            with closing(db):orig=actions(l)[j]['idx']
            new=x['menu'].index(x['region']+'#103Investigate')
            assert orig!=new
            out.append(dict(seed=s,seq=j,round=t['round'],ref=rel(path),before=t['choice'],base=orig,search=new))
    return out
def run(mode):
    points=starts()
    if mode=='plan':
        write('迷雾补测',[[t['seed'],t['seq'],t[k],'mist'+k,t['ref']]for t in points for k in ('base','search')])
        print('menus',len(points));return
    cfg=read(d/'冻结记录.json')
    controls=read(d/'v18迷雾补测核对.json')
    assert len(points)*2==len(controls)
    out=[]
    for t in points:
        j=t['seq'];p=d/t['ref'];a,h=replay(p,j)
        sides={}
        for k in ['base','search']:
            u,=[x for x in controls if x['seed']==t['seed'] and x['root']==j and x['forced']==[t[k]]]
            q=d/u['file']
            assert u['dll']==cfg['sha256']and sha(p)==u['parentSha']and sha(q)==u['sha']and u['source']=='Recorded'
            b,v=replay(q,j)
            assert a[:j+1]==b[:j+1] and ((h==v and a==b) if k=='base'else (h!=v and a[j+1]!=b[j+1]))
            sides[k]=dict(file=u['file'],end=u['ending'],hp=u['hp'],sanity=u['san'],damage=u['damage'])
        out.append(dict(t,replay=sides))
    save(d/'迷雾补测.json',out)
    print([(t['seq'],t['replay']['search']['end'])for t in out])
if __name__=='__main__':run(sys.argv[1])

