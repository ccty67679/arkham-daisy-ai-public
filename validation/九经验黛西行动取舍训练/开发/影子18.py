"""Evaluate only the first deviation. No predicted gains are included in test statistics."""
from 局面18 import *
sys.path.insert(0,str(m))
from 实装检查 import policy,parser,public
def run(arm):
    model,digest,pick=policy(m/'权重.json' if arm=='current' else d/'试版'/arm/'权重.json')
    results=[]
    for group in ('关键窗口','旧局','上轮开局'):
        subset=[];n=0
        for t in csv.DictReader((d/(group+'.csv')).open(encoding='utf-8-sig')):
            p=d/t['parent'];s=int(t['seed']);start=int(t['seq'])
            db,l=native(p)
            moves,_,_,_=parser(l,read(p.with_suffix('.json')))
            n+=1
            with closing(db):
                for j,u in sorted(moves.items()):
                    if j<start or u['idx']is None or u['question']!='PlayerWindowChooseOne':continue
                    b,=db.execute('select save from states where seq=?',(j,)).fetchone()
                    if b'c01109'not in b:continue
                    x=public(b);z=pick(model,x,u['idx'])
                    if not z:continue
                    row=dict(z,seq=j,group=group,seed=s,start=start,before=u['chosen'],after=x['menu'][z['submitted']],changed=u['idx']!=z['submitted'])
                    subset.append(row)
                    if row['changed']:
                        print(group,s,start,j,z['gate'],u['chosen'],'->',row['after'],round(z['gain'],3),z['support'],flush=True)
                        break
        print(group,n,'decisions',len(subset),'changes',Counter(t['gate'] for t in subset if t['changed']),flush=True)
        results+=subset
    save(d/(arm+'影子.json'),results)
if __name__=='__main__':run(sys.argv[1])

