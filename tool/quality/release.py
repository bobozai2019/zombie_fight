"""Build paths, package integrity, rehearsal and atomic activation."""
from pathlib import Path
import hashlib
import json
import os
import re
import stat
import subprocess
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
BUILDS = ROOT/'Builds'
ACTIVE = ROOT/'tool/quality/active.json'
NAME = re.compile(r'Candidate-[a-zA-Z0-9-]{1,64}')
REQUIRED = ['Expedition.exe','UnityPlayer.dll','Expedition_Data/globalgamemanagers']


def plain(path):
    if path.resolve(strict=True) != path or path.stat(follow_symlinks=False).st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise ValueError(f'Link or alias: {path}')
    return path


def candidate(name, create=False):
    if not NAME.fullmatch(name):
        raise ValueError('Choose a new direct child named Candidate-<id>')
    path = plain(BUILDS)/name
    if create:
        # Exclusive creation also rejects existing empty directories and aliases.
        path.mkdir(exist_ok=False)
    return plain(path)


def digest(path):
    plain(path)
    if any(f.name.endswith('_DoNotShip') for f in path.iterdir()):
        raise ValueError('Remove debug output before shipping')
    for name in REQUIRED:
        if not (path/name).is_file():
            raise FileNotFoundError(path/name)
    h = hashlib.sha256()
    for f in sorted(path.rglob('*')):
        # Root was resolved above. Reject nested reparse points before opening any file.
        if f.stat(follow_symlinks=False).st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError(f'Package contains a link: {f}')
        if f.is_file():
            with f.open('rb') as src:
                h.update(f.relative_to(path).as_posix().encode()+b'\0'+hashlib.file_digest(src,'sha256').digest())
    return h.hexdigest()


def verified(entry):
    folder = entry['folder']
    if folder == 'Hospital-3D' and entry['origin']=='existing':
        path = plain(BUILDS)/folder
    elif entry['origin']=='L4' and entry.get('run') and entry.get('source'):
        path = candidate(folder)
    else:
        raise ValueError('No verified release')
    if digest(path) != entry['sha256']:
        raise ValueError('Package changed. Stop and verify the previous release.')
    return path


def switch(entry, pointer=ACTIVE):
    previous = json.loads(pointer.read_text(encoding='utf8'))['active']
    verified(previous)
    verified(entry)
    temporary = pointer.with_name(str(uuid.uuid4())+'.json')
    with temporary.open('x',encoding='utf8') as output:
        json.dump(dict(active=entry,rollback=previous),output,indent=2)
        output.flush()
        os.fsync(output.fileno())
    os.replace(temporary,pointer)


def rehearse(name, source, out):
    path = candidate(name)
    before = digest(path)
    token = uuid.uuid4().hex
    profile = BUILDS/('Rehearsal-'+token)
    if profile.exists():
        raise FileExistsError(profile)
    for stage in ('fresh','resume'):
        log = out/(stage+'.log')
        process = subprocess.run([path/'Expedition.exe','-batchmode','-screen-fullscreen','0','-screen-width','1280',
                                  '-screen-height','720','-logFile',log],cwd=path,timeout=180,
                                 env={**os.environ,'EXPEDITION_REHEARSAL':token})
        text = log.read_text(encoding='utf8',errors='replace')
        if process.returncode or f'Rehearsal {stage} True' not in text or 'Exception:' in text:
            raise RuntimeError(f'{stage} startup failed: {log}')
        data = json.loads((profile/'hospital-v3.json').read_text(encoding='utf8'))
        for key,hard in [('normal',False),('isolation',True)]:
            g = data[key]
            if g['version']!=3 or g['state']!=1 or g['hard']!=hard or g['trips']!=1:
                raise ValueError('Unexpected saved campaign '+key)
    entry = dict(folder=name,origin='L4',source=source,run=out.name,sha256=before)
    exercise = out/'rollback.json'
    exercise.write_bytes(ACTIVE.read_bytes())
    original = json.loads(exercise.read_text())['active']
    switch(entry,exercise)
    switch(json.loads(exercise.read_text())['rollback'],exercise)
    if json.loads(exercise.read_text())['active'] != original or digest(path)!=before:
        raise ValueError('Rollback rehearsal failed')
    return dict(package=entry,profile=str(profile),rollback=original)


def launch():
    path = verified(json.loads(ACTIVE.read_text(encoding='utf8'))['active'])
    subprocess.Popen([path/'Expedition.exe','-single-instance','-screen-fullscreen','0',
                      '-screen-width','1280','-screen-height','720'],cwd=path)


if __name__=='__main__':
    if sys.argv[1:] == ['launch']:
        launch()
    elif len(sys.argv)==3 and sys.argv[1]=='reserve':
        print(candidate(sys.argv[2],True))
    elif len(sys.argv)==3 and sys.argv[1]=='activate':
        report = json.loads(Path(sys.argv[2]).read_text(encoding='utf8'))
        entry = report['release']['package']
        if (report['status']!='passed' or report['level']!='L4' or entry['source']!=report['candidate']
                or entry['run']!=report['run']):
            raise ValueError('Not a passed L4 report')
        from gate import digest as source_hash, inventory
        if source_hash(inventory()) != report['candidate']:
            raise ValueError('Source changed since L4')
        switch(entry)
    elif sys.argv[1:]==['rollback']:
        previous = json.loads(ACTIVE.read_text())['rollback']
        verified(previous)
        # Recovery also works when the current package has missing files.
        tmp = ACTIVE.with_name(uuid.uuid4().hex+'.json')
        tmp.write_text(json.dumps(dict(active=previous),indent=2))
        os.replace(tmp,ACTIVE)
    else:
        raise SystemExit('launch | reserve Candidate-ID | activate report.json | rollback')
