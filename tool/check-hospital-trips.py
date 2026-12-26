"""Read-only verification of an uninterrupted Windows input-test run."""
import base64, hashlib,json,sys
from pathlib import Path
d=Path(sys.argv[1])
def check(ok,what):
    if not ok: raise ValueError(what)
def read(file):
    env=json.loads(file.read_text(encoding='utf-8-sig'))
    payload=env['payload']
    check(base64.b64encode(hashlib.sha256(payload.encode()).digest()).decode()==env['checksum'],file)
    return json.loads(payload)
log=(d/'actions.txt').read_text(encoding='utf-8-sig').splitlines()
check(log[-1].startswith("PASS "),log[-1])
_,cid,last,clicks,win=log[-1].split()
start=d/'start.json'
projects=['dorm','lab','workshop','transport']
if start.exists():
    initial=read(start)
    check(initial==read(Path(__file__).resolve().parents[1]/'unity_project/TestData/Hospital/M5-Build/projects-locked.json'),"M5")
    jobs=projects
else:
    initial=dict(processed=[],settled=[],revision=0,camp=dict(hospitalWins=0))
    jobs=['escort','special','mixed','freight']+projects+['sample']
prior=initial
def snapshot(tag):
    global prior
    x=read(d/(tag+'.json'))
    check(x['campaignId']==cid and x['revision']>prior['revision'],tag)
    check(len(set(x['processed']))==len(x['processed'])==x['revision'],tag)
    check(x['processed'][:prior['revision']]==prior['processed'],tag)
    prior=x
    return x
for job in jobs:
    before=prior
    away=snapshot(job+'-away')
    run=away['activeRun']
    check(run['mission']==job and run['position']=='gate' and run['depth']==0,job)
    if job in ('special','mixed'):
        cargo=snapshot(job+'-cargo')['activeRun']
        check(cargo['hasSample'] and cargo['position']=='e' and cargo['id']==run['id'],job)
    lab=snapshot(job+'-lab')['activeRun']
    check(lab['id']==run['id'] and lab['position']=='lab' and lab['sealedFrom'],job)
    if job in projects+['sample']:
        check(lab['hasSample'],job)
    else:
        check(lab['orderClosed'] and lab['fullDelivery'] and not lab['hasSample'],job)
        check(all(x['remaining']==0 for x in lab['freight']),job)
    home=snapshot(job+'-home')
    check(home['phase']==0 and home['settled']==before['settled']+[run['id']],job)
    check(home['camp']['hospitalWins']==before['camp']['hospitalWins']+1,job)
    check(home['camp']['points']==away['camp']['points']+1,job)
    if job in projects:
        built=snapshot(job+'-built')['camp']
        check(built['projects']==home['camp']['projects']+[job] and built['points']==home['camp']['points']-1,job)
    print(job,run['seed'],away['revision'],home['revision'],home['camp']['hospitalWins'],home['lastReceipt'].replace('\n',' / '))
check(prior['camp']['projects']==projects and int(win)==prior['camp']['hospitalWins'],d)
final=read(d/'final.json')
if jobs[-1]=='sample' and prior['camp']['candidate']:
    check(any(row.startswith(str(prior["revision"])+' Camp Decline ') for row in log),"candidate input")
    check(final['revision']==prior['revision']+1 and final['processed'][:-1]==prior['processed'],last)
    check(final['camp']==dict(prior['camp'],candidate="") and final['settled']==prior['settled'],"decline")
else:
    check(prior==final,"final save")
check(final['revision']==int(last) and final['campaignId']==cid,last)
check(sum(1 for line in log if line.partition(" ")[0].isdigit() and line.endswith(")"))==int(clicks),"mouse input count")
print(log[-1])
frames=list(d.glob("*.png"))
hashes={hashlib.sha256(f.read_bytes()).digest() for f in frames}
print("screenshots",len(frames),"distinct",len(hashes),"NO VISUAL EVIDENCE" if len(hashes)<2 else "review separately")
if "--visual" in sys.argv[2:]:
    from PIL import Image
    size=tuple(map(int,log[0].split()[0].split("x")))
    check(size in [(1280,720),(1920,1080)],size)
    expected={"start"}|{f"order-{n}" for n in ([4,5,6,7] if start.exists() else [1,2,3,8,4,5,6,7,0])}
    for job in jobs:
        expected.update(job+"-"+tag for tag in ["away","fight","lab","home"])
        if job in projects: expected.add(job+"-built")
        if job in ["special","mixed"]: expected.add(job+"-cargo")
    check({p.stem for p in frames}==expected,expected-{p.stem for p in frames})
    # Captured before choosing a contract. The same menu at zero points and
    # with locked projects can legitimately recur across the first four trips.
    groups={}
    for file in frames:
        groups.setdefault(hashlib.sha256(file.read_bytes()).digest(),set()).add(file.stem)
    for names in groups.values():
        if len(names)>1:
            # Opening the next order immediately after construction can show
            # the same menu. Require identical persisted state in that case.
            if not names<={"order-1","order-2","order-3","order-8"}:
                pairs=[{job+"-built","order-"+str(n)} for job,n in zip(projects,[5,6,7,0])]
                check(names in pairs,("duplicate images",names))
                check(len({(d/(name+".json")).read_bytes() for name in names})==1,("different saves",names))
            print("same pre-selection menu",sorted(names))
    for file in frames:
        with Image.open(file) as im:
            check(im.size==size,file)
            check(all(hi-lo>100 for lo,hi in im.getextrema()[:3]),file)
            for top,bottom in ((0,72),(72,576),(576,720)):
                strip=im.crop((0,top*size[1]//720,size[0],bottom*size[1]//720))
                check(any(hi-lo>100 for lo,hi in strip.getextrema()[:3]),(file,top))
    print("image dimensions and channel range OK",size)

