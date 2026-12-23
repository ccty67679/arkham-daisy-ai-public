"""Cache only the visible prefix of each old V17 menu. No future state or result labels."""
from 局面18 import *
def extract(t):
    name,record=t
    p=d/record['parent'];s=int(record['seed']);i=int(record['seq'])
    db,l=native(p);result=[]
    with closing(db):
        for j,a in sorted(actions(l).items()):
            if j<i or a['idx']is None or a['question']!='PlayerWindowChooseOne':continue
            b,=db.execute('select save from states where seq=?',(j,)).fetchone()
            if b'c01109'not in b:continue
            x=public(b)
            if x['act']!='c01109' or x['foes']or (x['region']=='01112' and x['clues']!=0) or (x['region']!='01112'and x['health']!=1):continue
            result.append(dict(seq=j,base=a['idx'],name=a['chosen'],state=x))
    return dict(group=name,seed=s,start=i,menus=result)
if __name__=='__main__':
    jobs=[(k,t) for k in ('关键窗口','旧局','上轮开局')for t in csv.DictReader((d/(k+'.csv')).open(encoding='utf-8-sig'))]
    with ThreadPoolExecutor(3) as pool:rows=list(pool.map(extract,jobs))
    assert len(rows)==173
    save(d/'影子输入.json',rows);print(len(rows),sum(len(r['menus'])for r in rows))
