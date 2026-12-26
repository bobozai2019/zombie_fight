"""Run two independent changes against a disposable Unity project, never the working project."""
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET
import json
import shutil
import sys

CASE = 'Expedition.Tests.HospitalV2Tests.T08_LabOrder'
ROOT = Path(__file__).resolve().parents[2]
INPUTS = ['Assets', 'Packages', 'ProjectSettings', 'TestData']
MUTATIONS = [('HospitalCampaign.cs', 'u.inf+trip.rate>=100', 'u.inf+trip.rate>100', 'False'),
             ('HospitalRoutes.cs', 'if(u.inf==100)', 'if(u.inf>100)', 'null')]


def run(folder):
    folder = folder.resolve()
    if not folder.is_relative_to((ROOT/'tmp').resolve()) or folder == (ROOT/'tmp').resolve():
        raise ValueError('Mutation output must be isolated under tmp')
    project = folder/'unity_project'
    if not project.exists():
        for name in INPUTS:
            shutil.copytree(ROOT/'unity_project'/name, project/name)
    if project.is_symlink() or project.is_junction() or project.resolve() != project:
        raise ValueError(project)
    report = []
    for label, mutation in zip(['control','risk','turn'], [None,*MUTATIONS]):
        xml = folder/(label+'.xml')
        if xml.exists():
            raise FileExistsError(xml)
        source = project/'Assets/Scripts'
        for path in (ROOT/'unity_project/Assets/Scripts').rglob('*.cs'):
            copy = source/path.relative_to(ROOT/'unity_project/Assets/Scripts')
            if copy.resolve() != copy or path.samefile(copy) or path.read_bytes() != copy.read_bytes():
                raise ValueError(f'Source mismatch or alias {copy}')
        if mutation:
            name, old, new, expected = mutation
            target = source/'Model/Domain'/name
            original = target.read_bytes()
            if original.count(old.encode()) != 1:
                raise ValueError(old)
            line = original[:original.index(old.encode())].count(b'\n')+1
            target.write_bytes(original.replace(old.encode(),new.encode()))
        try:
            with (folder/(label+'.log')).open('wb') as log:
                result = subprocess.run(['unity','test',str(project),'--mode','EditMode','--filter',CASE,
                                         '--output',str(xml),'--timeout','900'],cwd=project,stdout=log,stderr=log)
        finally:
            if mutation:
                target.write_bytes(original)
        tree = ET.parse(xml)
        cases = tree.findall('.//test-case')
        if len(cases)!=1 or cases[0].get('fullname')!=CASE:
            raise ValueError('Unexpected case list')
        case = cases[0]
        message = case.findtext('failure/message','')
        stack = case.findtext('failure/stack-trace','')
        report.append(dict(label=label,exit=result.returncode,result=case.get('result'),message=message,
                           assertion=stack,change=f'{name}:{line} {old} -> {new}' if mutation else None))
        (folder/'mutation.json').write_text(json.dumps(report,indent=2),encoding='utf8')
        if mutation:
            if (result.returncode!=8 or case.get('result')!='Failed' or expected.lower() not in message.lower()
                    or 'T08_LabOrder' not in stack or f'Expected: {expected}' not in message or 'But was:' not in message):
                raise ValueError(report[-1])
        elif result.returncode or tree.getroot().get('result')!='Passed' or case.get('result')!='Passed':
            raise ValueError(report[-1])
    return report


if __name__ == '__main__':
    print(run(Path(sys.argv[1])))
