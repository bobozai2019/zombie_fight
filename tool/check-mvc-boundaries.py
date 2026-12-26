"""Inventory Unity assembly edges and serialized presentation references."""
import argparse
import hashlib
import json
import re
from pathlib import Path


def presentation_guids(project):
    result = set()
    for meta in (project / 'Assets/Scripts/View').rglob('*.meta'):
        match = re.search(r'^guid: ([0-9a-f]{32})$', meta.read_text(encoding='utf-8-sig'), re.M)
        if match:
            result.add(match[1])
    return result


def root_scripts(prefab):
    """Read script links on the root GameObject of a text-serialized Unity prefab."""
    text = prefab.read_text(encoding='utf-8-sig')
    roots, bindings = set(), []
    for block in re.split(r'^--- !u!', text, flags=re.M):
        if not block.startswith(('4 ', '224 ', '114 ')):
            continue
        obj = re.search(r'\bm_GameObject: \{fileID: (-?\d+)\}', block)
        if not obj:
            continue
        if block.startswith('114 '):
            ref = re.search(r'\bm_Script: \{[^}]*?guid: ([0-9a-f]{32})', block)
            if ref:
                bindings.append((obj[1], ref[1]))
        elif 'm_Father: {fileID: 0}' in block:
            roots.add(obj[1])
    return [guid for obj, guid in bindings if obj in roots]


def inventory(project, peer=None):
    assets = project / 'Assets'
    scripts = assets / 'Scripts'
    package = scripts / 'View'
    guid_index = {}
    asset_guids = {}
    assemblies = {}
    violations = []
    known = presentation_guids(peer) if peer else set()
    for meta in assets.rglob('*.meta'):
        guid = re.search(r'^guid: ([0-9a-f]{32})$', meta.read_text(encoding='utf-8-sig'), re.M)
        if guid:
            target = meta.with_suffix('')
            if guid[1] in guid_index:
                violations.append(f'duplicate GUID {guid[1]}: {meta.relative_to(project)}')
            if not target.exists():
                violations.append(f'orphan meta: {meta.relative_to(project)}')
            guid_index[guid[1]] = target
            if guid[1] != '0' * 32:
                asset_guids[target] = guid[1]
    for path in assets.rglob('*.asmdef'):
        info = json.loads(path.read_text(encoding='utf-8-sig'))
        assemblies[path] = info
    allowed = {
        'Expedition.Contracts': set(),
        'Expedition.Domain': set(),
        'Expedition.Application': {'Expedition.Domain', 'Expedition.Contracts'},
        'Expedition.Infrastructure': {'Expedition.Domain', 'Expedition.Application'},
        'Expedition.Bootstrap': {'Expedition.Domain', 'Expedition.Application',
                                 'Expedition.Infrastructure', 'Expedition.Contracts'},
    }
    edges = {}
    presentation = {a['name']: p.relative_to(package).parts[0]
                    for p, a in assemblies.items() if p.is_relative_to(package)}
    def resolve(ref):
        if ref.startswith('GUID:'):
            return assemblies.get(guid_index.get(ref[5:]), {}).get('name', ref)
        return ref

    owners = {}
    for path in [*assemblies, *assets.rglob('*.asmref')]:
        if path not in asset_guids:
            violations.append(f'missing or invalid GUID: {path.relative_to(project)}')
        if path.parent in owners:
            violations.append(f'multiple assembly definitions: {path.parent.relative_to(project)}')
        if path in assemblies:
            owner = assemblies[path]['name']
        else:
            owner = resolve(json.loads(path.read_text(encoding='utf-8-sig'))['reference'])
        owners[path.parent] = owner
        if path.is_relative_to(package) or owner in presentation:
            part = path.relative_to(package).parts[0] if path.is_relative_to(package) else None
            if presentation.get(owner) != part:
                violations.append(f'{path.relative_to(project)} -> {owner} (assembly ownership)')
    layers = {
        'Model': {'Expedition.Domain', 'Expedition.Contracts'},
        'Controller': {'Expedition.Application', 'Expedition.Infrastructure', 'Expedition.Edit'},
        'SceneScripts': {'Expedition.Bootstrap', None},
    }
    view_runtime = {}
    test_assemblies = {a['name'] for a in assemblies.values()
                       if 'TestAssemblies' in a.get('optionalUnityReferences', [])}
    for script in assets.rglob('*.cs'):
        if script not in asset_guids:
            violations.append(f'missing or invalid GUID: {script.relative_to(project)}')
        if not script.is_relative_to(scripts):
            violations.append(f'{script.relative_to(project)} outside Assets/Scripts')
            continue
        owner = next((owners[p] for p in script.parents if p in owners), None)
        layer = script.relative_to(scripts).parts[0]
        if layer == 'View':
            valid = presentation.get(owner) == script.relative_to(package).parts[0]
            if valid and owner not in test_assemblies:
                view_runtime[script] = presentation[owner]
        else:
            valid = owner in layers.get(layer, set())
        if not valid:
            violations.append(f'{script.relative_to(project)} -> {owner or "default assembly"} (wrong layer)')
    scene = assets / 'Scenes/Expedition.unity'
    bootstrap = scripts / 'SceneScripts/Bootstrap/GameBootstrap.cs'
    scene_text = scene.read_text(encoding='utf-8-sig') if scene.is_file() else ''
    script_refs = re.findall(r'\bm_Script:\s*\{[^}]*?\bguid:\s*([0-9a-f]{32})', scene_text)
    if script_refs.count(asset_guids.get(bootstrap)) != 1:
        violations.append('Expedition.unity must reference GameBootstrap exactly once')
    for path, info in assemblies.items():
        name = info['name']
        if name in edges:
            violations.append(f'duplicate assembly: {name}')
        deps = {resolve(ref) for ref in info.get('references', [])}
        edges[name] = sorted(deps)
        if name in allowed:
            if name in ('Expedition.Contracts', 'Expedition.Domain', 'Expedition.Application'):
                if not info.get('noEngineReferences'):
                    violations.append(f'{name} requires noEngineReferences')
            for dep in deps - allowed[name]:
                violations.append(f'{name} -> {dep}')
        for dep in deps & presentation.keys():
            if presentation.get(name) != presentation[dep]:
                violations.append(f'{name} -> {dep} (presentation dependency)')
        if name in presentation and 'TestAssemblies' not in info.get('optionalUnityReferences', []):
            if info.get('autoReferenced') is not False:
                violations.append(f'{name} must disable autoReferenced for presentation isolation')
            for dep in deps:
                if (dep != 'Expedition.Contracts' and not dep.startswith(('Unity.', 'UnityEngine.'))
                        and presentation.get(dep) != presentation[name]):
                    violations.append(f'{name} -> {dep}')
    links = []
    roots = [p.relative_to(project).as_posix() for p in assets.rglob('Presentation.prefab')
             if p.as_posix().endswith('/Resources/Expedition/Presentation.prefab')]
    if len(roots) != 1:
        violations.append(f'expected one presentation root, found {len(roots)}')
    for root in roots:
        if project / root not in asset_guids:
            violations.append(f'missing or invalid GUID: {root}')
        if not (project / root).is_relative_to(package):
            violations.append(f'presentation root outside package: {root}')
            continue
        prefab = project / root
        part = prefab.relative_to(package).parts[0]
        if not any(view_runtime.get(guid_index.get(g)) == part for g in root_scripts(prefab)):
            violations.append(f'{root} has no resolved root script from its presentation package')
    for path in assets.rglob('*'):
        if not path.is_file():
            continue
        with path.open('rb') as stream:
            header = stream.read(16)
            if (path.suffix.lower() not in {'.unity', '.prefab', '.asset', '.controller', '.mat', '.anim', '.meta'}
                    and not header.removeprefix(b'\xef\xbb\xbf').startswith(b'%YAML')):
                continue
            raw = header + stream.read()
        if path.suffix == '.meta':
            # The file's own GUID is an identity, not an asset reference.
            raw = re.sub(rb'^guid: [0-9a-f]{32}\r?$', b'', raw, flags=re.M)
        for guid in set(re.findall(rb'guid: ([0-9a-f]{32})', raw)):
            target = guid_index.get(guid.decode())
            if guid.decode() in known and (not target or not target.exists()):
                violations.append(f'{path.relative_to(project)} -> removed presentation GUID {guid.decode()}')
            if target and target.is_relative_to(package):
                if path.is_relative_to(package):
                    if target.is_relative_to(package) and path.relative_to(package).parts[0] != target.relative_to(package).parts[0]:
                        links.append((path.relative_to(project).as_posix(), target.relative_to(project).as_posix()))
                    continue
                links.append((path.relative_to(project).as_posix(), target.relative_to(project).as_posix()))
    return dict(assemblies=edges, roots=roots, missing=sorted(allowed.keys() - edges.keys()),
                violations=sorted(violations), external_asset_links=sorted(links))


def isolated_package(project, report):
    folder = project / 'Assets/Scripts/View'
    packages = [p for p in folder.iterdir() if p.is_dir()] if folder.is_dir() else []
    if len(packages) != 1 or len(report['roots']) != 1:
        report['violations'].append('swap comparison requires one installed presentation package and one root')
        return None
    package = packages[0]
    if not (project / report['roots'][0]).is_relative_to(package):
        report['violations'].append('presentation root is not owned by installed package')
    for item in folder.iterdir():
        if item not in (package, package.with_name(package.name + '.meta')):
            report['violations'].append(f'unowned presentation file: {item.name}')
    return package.name


def fixed_files(project):
    package = project / 'Assets' / 'Scripts' / 'View'
    for folder in ('Assets', 'ProjectSettings', 'Packages', 'TestData'):
        for path in (project / folder).rglob('*'):
            if path.is_file() and not path.is_relative_to(package):
                with path.open('rb') as stream:
                    digest = hashlib.sha256()
                    for chunk in iter(lambda: stream.read(1024 * 1024), b''):
                        digest.update(chunk)
                yield path.relative_to(project).as_posix(), digest.hexdigest()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--project', type=Path, default=Path(__file__).resolve().parents[1] / 'unity_project')
    parser.add_argument('--strict', action='store_true')
    parser.add_argument('--compare', type=Path, help='Verify two isolated builds with different presentation packages')
    args = parser.parse_args()
    report = inventory(args.project, args.compare)
    if args.compare:
        for project in (args.project, args.compare):
            if not (project / 'ProjectSettings' / 'ProjectVersion.txt').is_file():
                parser.error(f'not a Unity project: {project}')
        other = inventory(args.compare, args.project)
        left = isolated_package(args.project, report)
        right = isolated_package(args.compare, other)
        if left and right and left.casefold() == right.casefold():
            report['violations'].append('swap comparison requires different presentation packages')
        before, after = dict(fixed_files(args.project)), dict(fixed_files(args.compare))
        report['fixed_changes'] = sorted(p for p in before.keys() | after.keys() if before.get(p) != after.get(p))
        if report['fixed_changes']:
            report['violations'].append('fixed sources differ')
        if any(other[k] for k in ('missing', 'violations', 'external_asset_links')):
            report['violations'].append('comparison project failed boundary checks')
            report['comparison'] = other
    print(json.dumps(report, indent=2, ensure_ascii=False))
    if args.strict and any(report[k] for k in ('missing', 'violations', 'external_asset_links')):
        raise SystemExit(1)
