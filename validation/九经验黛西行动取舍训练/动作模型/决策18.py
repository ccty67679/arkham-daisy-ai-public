from 估值18 import *
LABELS={'hall':['study','attic','cellar'],'life':['return','medical','student','investigate'],'delay':['textbook','investigate'],'bank':['deep','return']}
def slate(x,base):
    if x['act']!='c01109' or x['foes'] or set(x['hand'])-set(ICONS) or not 0<=base<len(x['menu']):return
    room=x['region'];menu=x['menu']
    if room in ('01113','01114') and x['health']==1 and x['actions']==3 and not x['used'] and x['clues']<3 and x['here']>0 and menu[base]=='01035#1' and room+'#103Investigate' in menu:
        return 'delay',[base,menu.index(room+'#103Investigate')]
    if room in ('01113','01114') and x['health']==1 and x['actions']==1 and not x['used']and x['clues']>=3 and base==x['play'].get('07159') and HEAL[0]in menu:
        return 'bank',[base,menu.index(HEAL[0])]
    z=options(x)
    if z and base in z[1]:return z
def choose(model,x,base):
    z=slate(x,base)
    if not z:return
    family,ids=z
    f=values(x);v=dict(zip(COLS,f,strict=True))
    s=score(model,f) if family not in ('bank','delay') else dict(q=[0.]*9,votes=[0]*9)
    q=s['q'];w=s['votes']
    a=ids.index(base);act=x['actions'];cl=x['clues'];cash=x['resources'];hp=x['health'];san=x['sanity']
    def submit(i,gate,k=-1,sign=0):
        assert ids[i]>=0 and (i==a or k>=0 or sign==0)
        gain=q[k]*sign if k>=0 else 0
        support=w[k] if sign==1 else 96-w[k] if sign==-1 else 0
        return dict(x=f,slots=ids,base=base,submitted=ids[i],family=family,kind=LABELS[family][i],gate=gate,edge=k,dir=sign,
                    gain=gain,support=support,q=q,votes=w)
    def stay(tag):return submit(a,tag)
    def safe(i):return x['rooms'][i+1]==0 and (san if i==1 else hp)>1
    if family=='bank':
        if v['spell'] and v['wardIcons'] and cash<=2 and not (v['weak'] or v['evaded'] or v['hallEnemy']) and san>=3:
            return submit(1,'saveCash')
        return stay('equipment')
    if family=='delay':
        if v['weak'] or v['shield'] or v['evaded'] or x['rooms'][2+v['sideCellar']]:return stay('exposed')
        if v['armed']:return submit(1,'progress')
        return stay('delayrisk')
    if family=='life':
        if v['weak'] or v['evaded'] or san<=1:return stay('caution')
        if cl>=3 and a==0 and ids[2]>=0 and v['armedBoth'] and not v['shield'] and q[3]>=.10 and w[3]>=64:
            return submit(2,'soak',3,1)
        return stay('continue')
    if v['hallEnemy'] or hp<3 or san<4:return stay('hazard')
    if a!=2 and act==1 and not v['armed'] and not v['weak'] and v['hardReady'] and cash>=4 and hp>=4 and safe(2):
        if a==0 and q[8]<=-.05 and w[8]<=24:return submit(2,'prepared',8,-1)
        if a==1 and q[0]>=-.04:return submit(2,'icons')
    if a==2 and v['armed'] and not v['promise'] and safe(1):
        if act==1 and v['evaded'] and q[0]<=-.03 and w[0]<=24:return submit(1,'escape',0,-1)
        if (act==1 or (act==3 and cash<=2)) and q[0]<=-.10 and w[0]<=16:return submit(1,'tempo',0,-1)
    return stay('retain')

