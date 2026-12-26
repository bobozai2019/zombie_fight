"""Fail closed on inconsistent Unity Test Framework evidence."""
from collections import Counter
from pathlib import Path
import json
import os
import re
import shutil
import subprocess
import time
import xml.etree.ElementTree as ET


class Missing(Exception):
    pass


def require(value, message):
    if not value:
        raise ValueError(message)


def match(plan, actual, label):
    if not plan or not actual:
        raise Missing(label+' empty')
    a, b = Counter(plan), Counter(actual)
    if a != b or max(a.values()) != 1:
        raise ValueError(f'{label}: missing={list((a-b).elements())}, extra={list((b-a).elements())}')


def verify(plan, discovered, job, job_id, path, project, mode):
    match(plan, discovered, 'discovery')
    require(job_id and job.get('id') == job_id and job.get('status') == 'completed', 'incomplete or different job')
    results = job.get('results', [])
    if not results or not path.is_file() or not path.stat().st_size:
        raise Missing('No test cases or XML')
    match(plan, [r['fullName'] for r in results], 'job')
    summary = job['summary']
    if any(r['status'] in ('Skipped','Ignored','Inconclusive') for r in results):
        raise Missing('Required case skipped')
    root = ET.parse(path).getroot()
    require(root.tag=='test-run' and root.findall('test-suite'), 'Missing NUnit test run or suite')
    require(root.find(f".//property[@name='platform'][@value='{mode}']") is not None, 'Wrong platform')
    assemblies = root.findall(".//test-suite[@type='Assembly']")
    require(assemblies and all(Path(a.attrib['fullname']).resolve().parent == project/'Library/ScriptAssemblies'
                               for a in assemblies), 'Wrong project')
    cases = root.findall('.//test-case')
    match(plan, [c.attrib['fullname'] for c in cases], 'NUnit')
    require(not root.findall('.//failure') and not root.findall('.//reason'), 'NUnit failure, skip or teardown error')
    for node in [root,*root.iter('test-suite'),*cases]:
        require(node.get('result')=='Passed', 'Failed '+node.get('fullname',node.tag))
        if node.tag != 'test-case':
            n = len(node.findall('.//test-case'))
            require(n > 0 and int(node.attrib['passed'])==int(node.attrib['total'])==n and
                    all(int(node.attrib[k])==0 for k in ('failed','skipped','inconclusive')), 'Inconsistent suite counts')
    require(all(r['status']=='Passed' for r in results) and summary['passed']==summary['total']==len(plan)
            and all(summary[k]==0 for k in ('failed','skipped','inconclusive')), 'Inconsistent test job')
    return dict(planned=len(plan), discovered=len(discovered), executed=len(cases), job=job_id,
                seconds=job['duration'], passed=len(cases))


def save(path, obj):
    path.write_text(json.dumps(obj, ensure_ascii=False, indent=2)+'\n', encoding='utf8')


class Editor:
    def __init__(self, project, out):
        self.project, self.out = project.resolve(), out
        version = self.call('--version', raw=True)
        (out/'cli.txt').write_text(version)
        self.ready()
        self.before = self.command('console','status')
        save(out/'before.json',self.before)
        self.refresh()

    def call(self,*args,raw=False):
        cmd = ['unity',*map(str,args)]
        if not raw:
            cmd += ['--project-path',str(self.project),'--format','json']
        p = subprocess.run(cmd,cwd=self.project,capture_output=True,encoding='utf8',timeout=90)
        if p.returncode:
            raise RuntimeError(f'{args}: {p.returncode} {p.stderr} {p.stdout[:800]}')
        if raw:
            return p.stdout
        if args[:3]==('command','test','list'):
            return [json.loads(line)['FullName'] for line in p.stdout.splitlines() if line.strip()]
        return json.loads(p.stdout)

    def ready(self):
        instances = self.call('status')['data']['instances']
        if len(instances)!=1 or instances[0]['state']!='ready' or Path(instances[0]['projectPath'])!=self.project:
            raise RuntimeError('Editor not ready for '+str(self.project))
        return instances[0]

    def command(self,*args):
        return self.call('command',*args)

    def poll(self, read, done, seconds):
        end = time.monotonic()+seconds
        last = ''
        while time.monotonic()<end:
            time.sleep(3)
            try:
                self.ready()
                result = read()
            except (RuntimeError, subprocess.TimeoutExpired) as e:
                last = str(e)
                continue
            if done(result):
                return result
            last = str(result)[:240]
        raise TimeoutError(last)

    def refresh(self):
        reply = self.command('asset','refresh')
        if reply.get('compiling'):
            status = self.poll(lambda:self.command('script','recompile_status'),
                               lambda x:x['status'] in ('completed','failed'),600)
            save(self.out/'compile.json', status)
            require(status['status']=='completed' and not status['failed'] and not status['errors'], 'Compilation failed')
        self.console()

    def console(self):
        after = self.command('console','status')
        save(self.out/'after.json',after)
        truth = after['groundTruth']
        require(truth and not truth['compiling'] and not truth['compilationFailed'] and
                after['counts']['error']<=self.before['counts']['error'] and
                truth['consoleErrors']<=self.before['groundTruth']['consoleErrors'], 'Console or compilation errors')

    def discover(self, mode):
        return self.command('test','list','--mode',mode)

    def test(self, mode, plan):
        discovered = self.discover(mode)
        save(self.out/(mode+'-discovery.json'),discovered)
        match(plan,discovered,mode)
        settings = (self.project/'ProjectSettings/ProjectSettings.asset').read_text(encoding='utf8')
        xml = Path(os.environ['USERPROFILE'])/'AppData/LocalLow'
        for key in ('companyName','productName'):
            part = re.search(r'^  '+key+r': (.+)$',settings,re.M)[1]
            require(part not in ('.','..') and Path(part).name==part,'Unsafe results path')
            xml /= part
        xml /= 'TestResults.xml'
        previous = xml.stat().st_mtime_ns if xml.exists() else 0
        start = time.time_ns()
        ticket = self.command('test','run','--mode',mode,'--async-tests','true','--timeout','1500')
        save(self.out/(mode+'-ticket.json'),ticket)
        jid = ticket['operation']['id']
        job = self.poll(lambda:self.command('test','status','--id',jid),
                        lambda x:x.get('status') not in ('running','queued','pending','started','inProgress'),1600)
        save(self.out/(mode+'.json'),job)
        if not xml.exists() or xml.stat().st_mtime_ns <= previous or xml.stat().st_mtime_ns < start-2_000_000_000:
            raise Missing('Missing fresh XML for '+jid)
        target = self.out/(mode+'.xml')
        shutil.copyfile(xml,target)
        return verify(plan,discovered,job,jid,target,self.project,'EditMode' if mode=='editor' else 'PlayMode')
