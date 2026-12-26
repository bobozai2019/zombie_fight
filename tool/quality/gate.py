"""Local quality gate. Freeze independently of the candidate, then run against the approved manifest."""
from collections import Counter
from datetime import date
from pathlib import Path
import argparse
import hashlib
import json
import re
import subprocess
import sys
import uuid

from evidence import Editor, Missing, require, save
import mutation
import probes
import release

ROOT = release.ROOT
PROJECT = ROOT/'unity_project'
TOOLS = ROOT/'tool'
HERE = TOOLS/'quality'
BLOCK = set('CS002 UNITY001 UNITY003 ARCH001 ARCH002 ARCH003 ARCH004 ARCH005 SAVE001 GAME001 GAME002 GAME003'.split())


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    with path.open('rb') as src:
        return hashlib.file_digest(src,'sha256').hexdigest()


def digest(obj):
    return hashlib.sha256(json.dumps(obj,sort_keys=True).encode()).hexdigest()


def inventory():
    roots = [PROJECT/name for name in mutation.INPUTS]+[TOOLS,ROOT/'docs/design',ROOT/'docs/engineering']
    paths = [p for d in roots for p in d.rglob('*') if p.is_file() and '__pycache__' not in p.parts]
    paths += list(ROOT.glob('*.bat')) + [p for p in (ROOT/'.editorconfig',PROJECT/'.editorconfig',ROOT/'.gitignore') if p.exists()]
    return {p.relative_to(ROOT).as_posix():sha(p) for p in sorted(paths)}


def run(cmd, log, cwd=ROOT, codes=(0,)):
    with log.open('wb') as f:
        r = subprocess.run(cmd,cwd=cwd,stdout=f,stderr=f,timeout=2400)
    if r.returncode not in codes:
        raise ValueError(f'{cmd[0]} exit={r.returncode} see {log.name}')


def scan(out, scripts=PROJECT/'Assets/Scripts'):
    artifacts = out/'artifacts'
    run(['dotnet','build',HERE/'Scan.csproj','--artifacts-path',artifacts,'--nologo'],out/'dotnet.log')
    run(['dotnet',artifacts/'bin/Scan/debug/Scan.dll',scripts,HERE/'owners.json'],out/'scan.json')
    probes.check(artifacts/'bin/Scan/debug/Scan.dll', HERE/'owners.json',out,BLOCK)
    return read(out/'scan.json')


def differences(before, now):
    return sorted(p for p in before.keys() | now.keys() if before.get(p)!=now.get(p))


def scope(before, now, task):
    changes = differences(before,now)
    outside = set(changes)-set(task['allow'])
    protected = [f for f in changes if any(f.startswith(p) for p in task['protect'])]
    require(not outside and not protected, f'Out of scope {sorted(outside)} protected {protected}')
    for f in changes:
        if f.startswith('tool/') or '/Tests/' in f or f.endswith(('Contracts.cs','IPresentation.cs','HospitalCampaign.cs','HospitalRules.cs','HospitalPoints.cs')) or f.endswith(('.asmdef','.meta','.bat','.editorconfig','Store.cs','.json')):
            require(task.get('review',{}).get(f), 'Review reason required: '+f)
    return changes


def delta(old,new):
    def key(f):
        return tuple(f[k] for k in ('id','file','symbol','detail'))
    counts = Counter(map(key,old))
    for item in new:
        k = key(item)
        if counts[k]:
            counts[k] -= 1
        else:
            yield item


def plans(base,task):
    result = {}
    for mode in ['editor','playmode']:
        names = set(base['tests'][mode])
        for old, reason in task['remove'].get(mode,{}).items():
            require(old in names and reason.strip(), 'Unreviewed test removal '+old)
            names.remove(old)
        result[mode] = sorted(names.union(task['add'].get(mode,[])))
        require(result[mode], 'Empty required set')
    return result


def checks(out, task, base, files, report):
    report['changes'] = differences(base['files'],files)
    changed = scope(base['files'],files,task)
    run([sys.executable,'-X','utf8',TOOLS/'check-mvc-boundaries.py','--strict'],out/'mvc.json')
    cs = [f for f in changed if f.endswith('.cs') and f.startswith('unity_project/Assets/') and f in files]
    run([sys.executable,'-X','utf8',TOOLS/'review-scope.py',*cs],out/'index.txt')
    for name in changed:
        if name.endswith('.html') and name in files:
            html = (ROOT/name).read_text(encoding='utf8')
            require(html.rstrip().lower().endswith('</html>'), 'Truncated HTML '+name)
            for i,body in enumerate(re.findall(r'<script(?: [^>]*)?>(.*?)</script>',html,re.S|re.I)):
                source = out/(Path(name).name+str(i)+'.js')
                source.write_text(body,encoding='utf8')
                run(['node','--check',source],source.with_suffix('.log'))
    result = scan(out)
    report['roslyn'] = result['roslyn']
    report['protected'] = task['protect']
    report['reviews'] = task['review']
    report['selection'] = 'All frozen cases, including parameters and approved changes'
    report['exceptions'] = task.get('exceptions',{})
    report['newDiagnostics'] = list(delta(base['diagnostics'], result['findings']))
    report['largeTypes'] = {k:v for k,v in result['sizes'].items() if v>300}
    for item in report['newDiagnostics']:
        if item['id'] in BLOCK:
            raise ValueError(str(item))
        if item['id'] in ('TEST001','UNITY004'):
            require(task.get('review',{}).get('unity_project/Assets/Scripts/'+item['file']),str(item))
    for name in cs:
        source = (ROOT/name).read_text(encoding='utf-8-sig')
        if re.search(r'#pragma\s+warning\s+disable|SuppressMessage\(|\[(?:Ignore|Explicit)\b',source):
            require(task.get('exceptions',{}).get(name), 'Suppression review '+name)
        if '/Tests/' not in name and re.search(r'["\x27](?:\.\./)?(?:tmp|tasks?)[/\\]',source):
            raise ValueError('Runtime temporary dependency '+name)
    for path,exc in task.get('exceptions',{}).items():
        require(date.fromisoformat(exc['expires'])>=date.today() and all(exc[k] for k in
                ('owner','reason','rule','reviewer','alternative')), 'Invalid exception '+path)
    if cs:
        for f in cs:
            lengths = [len(line) for line in (ROOT/f).read_text(encoding='utf-8-sig').splitlines()]
            if lengths and max(lengths)>120:
                report.setdefault('longLines',{})[f] = dict(over120=sum(n>120 for n in lengths),over160=sum(n>160 for n in lengths))
        run(['dotnet','format','whitespace',PROJECT/'Assets/Scripts','--folder','--verify-no-changes',
             '--include',*[ROOT/f for f in cs]],out/'format.log',codes=(0,2))
        log = (out/'format.log').read_text(encoding='utf8',errors='replace')
        report['formatAdvisory'] = log.count('WHITESPACE')


def perform(args, out, report):
    files = inventory()
    report['candidate'] = digest(files)
    report['source'] = digest({k:v for k,v in files.items() if k.startswith('unity_project/')})
    save(out/'files.json',files)
    run([sys.executable,'-B','-X','utf8',HERE/'test_gate.py'],out/'self-test.log')
    if args.freeze:
        editor = Editor(PROJECT,out)
        data = scan(out)
        tests = {mode:editor.discover(mode) for mode in ('editor','playmode')}
        require(all(tests.values()) and files==inventory(),'Empty or changing baseline')
        editor.console()
        save(out/'baseline.json',dict(files=files,tests=tests,diagnostics=data['findings']))
        save(out/'task-template.json',dict(id='',version=1,basis='',status='draft',baseline=sha(out/'baseline.json'),
            allow=[],protect=[],review={},exceptions={},add={},remove={},manual=[],performance={}))
        report['baseline'] = sha(out/'baseline.json')
        return
    task,base = read(args.task),read(args.baseline)
    report.update(task=task['id'],version=task['version'],basis=task['basis'],manual=task['manual'],
                  baseline=sha(args.baseline),contract=sha(args.task))
    require(task['baseline']==report['baseline'] and task['status']=='active','Stale baseline or inactive contract')
    require(task['id'] and task['basis'] and task['version'], 'Task version and confirmed basis required')
    checks(out,task,base,files,report)
    plan = plans(base,task)
    report['plan'] = {k:len(v) for k,v in plan.items()}
    save(out/'required.json',plan)
    level = int(args.level[1])
    if level>=3:
        require(task.get('performance'), 'L3 requires a performance baseline')
        report['mutations'] = mutation.run(out/'mutation')
    editor = Editor(PROJECT,out)
    report['environment'] = editor.ready()
    report['tests'] = {}
    try:
        for mode in ['editor','playmode'][:min(2,level)]:
            report['tests'][mode] = editor.test(mode,plan[mode])
            editor.console()
        if level>=3:
            report['performance'] = compare(out/'editor.xml',task['performance'])
        if level==4:
            require(not task['manual'], 'Resolve pending reviews before release')
            require(args.folder and files==inventory(),'Missing folder or changed candidate')
            release.verified(read(release.ACTIVE)['active'])
            run(['powershell.exe','-NoProfile','-File',TOOLS/'Build-Expedition.ps1','-Folder',args.folder],
                out/'build.log')
            report['release'] = release.rehearse(args.folder,report['candidate'],out)
    finally:
        editor.console()
    require(files==inventory() and report['contract']==sha(args.task) and report['baseline']==sha(args.baseline),
            'Source or plan changed during run. Discard this evidence.')


def compare(xml, baseline):
    import xml.etree.ElementTree as ET
    times = {case.attrib['fullname']:float(case.attrib['duration']) for case in ET.parse(xml).iter('test-case')}
    require(baseline and all(k in times and v>0 for k,v in baseline.items()),'Missing performance sample')
    return {k:dict(before=v,seconds=times[k],ratio=round(times[k]/v,3)) for k,v in baseline.items()}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--level',choices=['L0','L1','L2','L3','L4'],default='L0')
    parser.add_argument('--task',type=Path)
    parser.add_argument('--baseline',type=Path)
    parser.add_argument('--folder')
    parser.add_argument('--freeze',action='store_true')
    args = parser.parse_args()
    out = ROOT/'tmp/quality'/uuid.uuid4().hex
    out.mkdir(parents=True)
    print(out,flush=True)
    report = dict(run=out.name,level=args.level,project=str(PROJECT),status='blocked')
    try:
        perform(args,out,report)
        report['status']='passed'
    except Missing as error:
        report.update(status='not-run',error=str(error))
    except (ValueError,KeyError,AssertionError) as error:
        report.update(status='failed',error=str(error))
    except Exception as error:
        report.update(status='blocked',error=repr(error))
    finally:
        if report['status']!='passed':
            for mode in ('editor','playmode'):
                job = out/(mode+'.json')
                if job.exists():
                    failures = [r for r in read(job).get('results',[]) if r.get('status')!='Passed']
                    if failures:
                        report['firstFailure']=failures[0]
                        break
        save(out/'report.json',report)
        summary = [f"# {args.level} {report['status']}",'']
        for k in ('task','version','basis','candidate','baseline','plan','tests','performance','error','firstFailure','manual','release','changes'):
            if k in report:
                summary.append(f"- **{k}** {report[k]}")
        (out/'report.md').write_text('\n'.join(summary)+'\n',encoding='utf8')
        print('\n'.join(summary[:12]))
    return {'passed':0,'failed':1,'not-run':2,'blocked':3}[report['status']]


if __name__=='__main__':
    sys.exit(main())
