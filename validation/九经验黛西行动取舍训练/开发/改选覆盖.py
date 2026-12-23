"""Public-feature funnel from observed menus. No policy changes."""
from 局面18 import *
cols=read(m/'权重.json')['schema']
def detail(z):
    counts=Counter();actions=Counter()
    for t in z:
        x=dict(zip(cols,t['x'],strict=True));orig=t['slots'].index(t['base'])
        if t['changed']:actions[t['gate']]+=1
        if t['family']=='hall':
            counts['hall']+=1
            counts[['oldBook','attic','cellar'][orig]]+=1
            if orig==2 and x['armed'] and not x['promise']:
                counts['armed']+=1
                if x['actions']==1 or (x['actions']==3 and x['cash']<=2):
                    counts['tempo']+=1
                    if t['q'][0]<=-.10 and t['votes'][0]<=16:counts['support']+=1
            if orig!=2 and x['actions']==1 and not x['armed'] and not x['weak'] and x['hardReady']and x['cash']>=4 and x['hp']>=4:
                counts['ready']+=1
        elif t['family']=='life':
            counts['life']+=1
            if x['clues']>=3 and orig==0 and t['slots'][2]>=0 and x['armedBoth']and not x['shield']:
                counts['student']+=1
        else:counts[t['family']]+=1
    return dict(all=len(z),condition=counts,changed=actions)
if __name__=='__main__':
    paths=[d/'p2上轮开局评分.json',nf/'实装复算.json']
    stats=[detail(read(p)['events'])for p in paths]
    save(d/'改选覆盖.json',dict(old=stats[0],fresh=stats[1]))
    print(stats)

