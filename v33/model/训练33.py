"""Refit from the frozen action pairs and check the original held-out evaluation in memory."""
from collections import defaultdict
from pathlib import Path
import json
import math
import numpy as np
from 拟合33 import fit, matrix, features, export, NAMES, LOWER, UPPER

HERE = Path(__file__).resolve().parent

def read(name):
    return json.loads((HERE / name).read_text(encoding="utf-8-sig"))

def compare(a, b, label):
    if isinstance(b, dict) and isinstance(a, dict) and a.keys() == b.keys():
        for k in b:
            compare(a[k], b[k], label + "." + k)
    elif isinstance(b, list) and isinstance(a, list) and len(a) == len(b):
        for i, (x, y) in enumerate(zip(a, b)):
            compare(x, y, f"{label}[{i}]")
    elif isinstance(b, float):
        if not math.isclose(a, b, rel_tol=1e-9, abs_tol=1e-11):
            raise ValueError(f"{label} differs: {a} vs {b}")
    elif a != b:
        raise ValueError(f"{label} differs")

def assess(rows, pred, y, w):
    diff=abs(y)>1e-9
    def mean(q):
        return float(np.average(q,weights=w))
    out=dict(pairs=len(y),seeds=len({r['seed'] for r in rows}),unequal=int(diff.sum()),
             direction=int(np.sum((pred*y>0)&diff)),flat=int(np.sum((pred==0)&diff)),
             mse=mean((pred-y)**2),mae=mean(abs(pred-y)),oracleGain=mean(np.maximum(y,0.)))
    for margin in (0,.035,.07,.1):
        select=pred>margin
        gain=select*y
        out[str(margin)]=dict(picks=int(select.sum()),better=int(((y>1e-9)&select).sum()),
                              worse=int(((y< -1e-9)&select).sum()),meanGain=mean(gain),
                              regret=mean(np.maximum(y,0.)-gain))
    return out

def paired(rows,p,b,y,w):
    # One resampling unit per deal, retaining all same-root alternatives.
    # The ratio is recomputed for subgroups containing partial seed weights.
    changed=abs(y)>1e-9
    arr=np.c_[w, w*((p-y)**2-(b-y)**2), w*y*((b>0).astype(int)-(p>0).astype(int)),
              w*changed, w*changed*((p*y>0).astype(int)-(b*y>0).astype(int))]
    seeds=sorted({r['seed']for r in rows})
    lookup={n:i for i,n in enumerate(seeds)}
    totals=np.zeros((len(seeds),arr.shape[1]))
    np.add.at(totals,[lookup[r['seed']] for r in rows],arr)
    rng=np.random.default_rng(331804)
    def summarize(vals):
        finite=vals[np.isfinite(vals)]
        return np.quantile(finite,[.025,.975]).tolist() if len(finite) else None
    bs=np.vstack([totals[rng.integers(len(seeds),size=(500,len(seeds)))].sum(axis=1)for _ in range(40)])
    sums=totals.sum(axis=0)
    detail={}
    for key,a,b_idx in [('mse',1,0),('regret',2,0),('directionRate',4,3)]:
        sample=bs[:,b_idx]>0
        detail[key]=dict(delta=float(sums[a]/sums[b_idx]) if sums[b_idx]>0 else None,
                         ci95=summarize(bs[sample,a]/bs[sample,b_idx]),replicates=int(sample.sum()))
    detail['selectionChanges']={str(z):int(np.sum((p>z)!=(b>z)))for z in (0,.035,.07,.1)}
    return detail

def groups(r):
    a,b,s=r['a'],r['b'],r['state']
    key=['all','new32'if r['version']=='v32'else 'legacy', 'safe'if s['safe']else 'unsafe']
    if 'parlor'in (a['kind'],b['kind']):key.append('door')
    elif a['dmg'] and b['dmg']:key.append('attackVsAttack')
    else:key.append('dodgeVsAttack')
    if any(e['dmg']>=s['gap']for e in (a,b)):key.append('lethal')
    if any(features(s,e)[2] or features(s,e)[3]for e in (a,b)):key.append('lostExitOrFinish')
    if min(s['hp'],s['san'])<=2:key.append('fragile')
    return key

def evaluate(rows,model,legacy):
    x,y,w,_=matrix(rows)
    compare=dict(fit33=x@model['coeff'],frozen32=x[:,:2]@legacy['boss']['coeff'][:2],refit2=x@model['refit'])
    bins=defaultdict(list)
    for index,r in enumerate(rows):
        for key in groups(r):bins[key].append(index)
    out={}
    for key,idx in bins.items():
        subset=[rows[i]for i in idx]
        summary={k:assess(subset,p[idx],y[idx],w[idx])for k,p in compare.items()}
        for tag in ('frozen32','refit2'):
            summary['vs_'+tag]=paired(subset,compare['fit33'][idx],compare[tag][idx],y[idx],w[idx])
        out[key]=summary
    return out,compare

def decision(model,report):
    a=report['all']
    # Acceptance tests fix the interpretation of the evidence, not the weights.
    tests=dict(nested=model['nestedMSE']<model['refitMSE'],
        total=a['vs_frozen32']['mse']['ci95'][1]<0,
        assisted=a['vs_refit2']['mse']['delta']<0,
        directions=a['fit33']['direction']>=a['frozen32']['direction'],
        regret=a['vs_frozen32']['regret']['delta']<=0,
        new32=report['new32']['vs_frozen32']['mse']['delta']<=0,
        legacy=report['legacy']['vs_frozen32']['mse']['delta']<=0)
    return dict(criteria=tests,recommendation='candidate' if all(tests.values())else 'shadow')

def main():
    if not __debug__:
        raise SystemExit("Run without -O to keep the training assertions enabled.")
    rows = read("输入33.json")
    boss = [r for r in rows if r["state"]["phase"] == "boss"]
    train = [r for r in boss if r["split"] == "train"]
    valid = [r for r in boss if r["split"] == "valid"]
    seeds = {r["seed"] for r in train}
    assert len(train) == 417 and len(valid) == 133
    assert seeds.isdisjoint(r["seed"] for r in valid)
    legacy = read("权重32.json")
    model, _, _ = fit(train)
    params = dict(early=legacy["early"], boss=dict(
        **model["chosen"], trainPairs=len(train), trainSeeds=len(seeds),
        features=NAMES, coeff=model["coeff"], refit2=model["refit"],
        lower=LOWER.tolist(), upper=UPPER.tolist()))
    frozen = read("权重33.json")
    compare(params, frozen, "weights")
    compare({k: model[k] for k in ["grid", "outer", "nestedMSE", "refitMSE"]},
            read("内折33.json"), "cross validation")
    generated = export(frozen["boss"]["coeff"], frozen["early"]["coeff"])
    assert generated.strip() == (HERE / "Fit33.cs").read_text(encoding="utf-8-sig").strip()
    deployed = generated.replace("bool safe){", "bool safe,bool verifiedPair=false){").replace(
        "bool tight=safe", "bool tight=!verifiedPair&&safe")
    live = (HERE.parent / "src" / "Net22.cs").read_text(encoding="utf-8-sig")
    assert deployed.strip() in live, "Unexpected runtime change in Fit33"
    print("Refit OK. Training pairs", len(train), "chosen", model["chosen"])
    report, _ = evaluate(valid, model, legacy)
    check = dict(method="seed-bootstrap-20000", valid=report, decision=decision(model, report),
                 trainPairs=len(train), trainSeeds=len(seeds), nested=model["nestedMSE"],
                 refit=model["refitMSE"])
    compare(check, read("验证33.json"), "validation")
    print("Held-out evaluation OK. Validation pairs", len(valid), "MSE", report["all"]["fit33"]["mse"])

if __name__ == "__main__":
    main()
