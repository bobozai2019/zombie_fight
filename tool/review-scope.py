"""Read-only lookup for the hospital review guide."""
import argparse
from collections import Counter, defaultdict
from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / 'unity_project/Assets'
GUIDE = ROOT / 'docs/engineering/审核索引.md'
ARCHIVE = ROOT / 'docs/archive'
LINK = re.compile(r'\[([^\]]+)\]\(([^)#]+\.cs)(?:#[^)]*)?\)')


def read(path):
    return path.read_text(encoding='utf-8-sig')


def relative(path):
    return path.relative_to(ROOT).as_posix()


def guid(data):
    match = re.search(rb'^guid: ([0-9a-f]{32})\s*$', data, re.M)
    if not match:
        raise ValueError('无法识别脚本 GUID')
    return match[1]


def scripts():
    current = {}
    for path in ASSETS.rglob('*.cs'):
        key = guid(path.with_suffix('.cs.meta').read_bytes())
        if key in current:
            raise ValueError(f'GUID 冲突 {path} / {current[key]}')
        current[key] = path
    return set(current.values())


def references(directory):
    refs = defaultdict(list)
    counts = Counter()
    for page in sorted(directory.rglob('*.md')):
        for number, line in enumerate(read(page).splitlines(), 1):
            for _, link in LINK.findall(line):
                if '://' in link:
                    continue
                old = (page.parent / link).resolve()
                path = old
                if not path.is_file():
                    counts['missing'] += 1
                    print(f'未定位 {relative(page)}:{number} {link}')
                    continue
                counts['current'] += 1
                refs[path].append(f'{relative(page)}:{number}')
    return refs, counts


def review_rows(current):
    # The Markdown table is the only list of review topics and sample tests.
    lines = read(GUIDE).splitlines()
    start = lines.index('<!-- review:start -->') + 1
    for i in range(start, lines.index('<!-- review:end -->', start)):
        line = lines[i]
        if not line.startswith('|') or line.startswith(('| 行为 |', '| ---')):
            continue
        topic, rule, source, tests, focus = (c.strip() for c in line.strip('|').split('|'))
        files = set()
        cases = []
        for label, link in LINK.findall(source + ' ' + tests):
            path = (GUIDE.parent / link).resolve()
            if path not in current:
                raise ValueError(f'{topic} 找不到 {link}')
            files.add(path)
            if (label,link) in LINK.findall(tests):
                content = read(path)
                method = re.search(r'\bpublic\s+(?:void|IEnumerator)\s+' + re.escape(label) + r'\s*\(', content)
                if not method:
                    raise ValueError(f'{topic} 找不到 {path.name} 中的 {label}')
                # Partial classes can have different names from their source files.
                fixture = re.search(r'(?m)^\s*public\s+(?:(?:sealed|partial)\s+)*class\s+(\w+)', content)
                if not fixture:
                    raise ValueError(f'{topic} 找不到 {path.name} 的测试类')
                number = content.count('\n', 0, method.start()) + 1
                cases.append(f'{fixture[1]}.{label}  {relative(path)}:{number}')
        if not cases:
            raise ValueError(f'{topic} 缺少样例测试')
        yield files, f'{topic}  {rule}  {relative(GUIDE)}:{i+1}\n  {focus}\n  ' + '\n  '.join(cases)


def main():
    parser = argparse.ArgumentParser(description='按当前脚本查审核入口。省略文件时核对索引。')
    parser.add_argument('files', nargs='*', help='唯一文件名或工作区相对路径')
    parser.add_argument('--history', action='store_true', help='同时显示历史文档行号')
    args = parser.parse_args()
    current = scripts()
    rows = list(review_rows(current))
    if not rows:
        raise ValueError('审核表为空')
    selected = set()
    for name in args.files:
        path = Path(name)
        if len(path.parts) == 1:
            matches = [p for p in current if p.name.casefold() == name.casefold()]
            if len(matches) != 1:
                parser.error(f'文件名不存在或不唯一，请指定路径 {name}')
            path = matches[0]
        else:
            path = (ROOT / path).resolve()
            if path not in current:
                parser.error(f'没有对应的主工程脚本 {name}')
        selected.add(path)
    unresolved = 0
    for folder in (ROOT / 'docs/design', ARCHIVE):
        refs, counts = references(folder)
        unresolved += counts['missing']
        if not selected:
            print(f"{relative(folder)}  现址 {counts['current']}  未定位 {counts['missing']}")
        elif folder != ARCHIVE or args.history:
            for path in sorted(selected):
                for ref in dict.fromkeys(refs[path]):
                    print(f'{path.name}  {ref}')
    mapped = set().union(*(files for files, _ in rows))
    print(f'{len(current)} 个脚本，审核表关联 {len(mapped)} 个脚本、{len(rows)} 组行为。仅供定位，未运行测试。')
    for path in sorted(selected):
        print(relative(path))
        if path not in mapped:
            unresolved += 1
            print('  未编入审核表，需要人工确认影响范围。')
    for files, summary in rows:
        if files & selected:
            print(summary)
    return int(unresolved > 0)


if __name__ == '__main__':
    raise SystemExit(main())
