"""Check the thesis (inline or separate appendix) and IEEE citation order."""
import argparse
import csv
import re
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MAIN = ROOT / 'KLTN0127_Langfens_Full_Thesis.md'
APPENDIX = ROOT / 'KLTN0127_Langfens_PhuLuc.md'
START = '# CHƯƠNG 1.'
BIB = '# TÀI LIỆU THAM KHẢO'
APP_START = '# PHỤ LỤC A.'
CITE = re.compile(r'\\?\[(\d+)\\?\]')  # includes escaped brackets in Markdown tables
MIN_REFS = 47


def require(ok, detail):
    if not ok:
        raise ValueError(detail)


def ids(text):
    return [int(n) for n in CITE.findall(text)]


def split(text):
    front, rest = text.split(START)
    body, refs_and_app = rest.split(BIB)
    if APP_START in refs_and_app:
        refs, app_tail = refs_and_app.split(APP_START, 1)
        refs = refs.rstrip()
        if refs.endswith('---'):
            refs = refs[:-3].rstrip()
        inline_app = APP_START + app_tail
    else:
        refs, inline_app = refs_and_app, ''
    require(not ids(front), 'Citations outside chapters 1–6')
    entries = re.findall(r'^\[(\d+)\] (.+)$', refs, re.M)
    expected = list(range(1, len(entries) + 1))
    require(len(entries) == len(refs.strip().split('\n\n')) and len(entries) >= MIN_REFS, 'Unexpected bibliography layout')
    require([int(n) for n, _ in entries] == expected, 'Missing, unordered or duplicate bibliography keys')
    require(len(set(v for _, v in entries)) == len(entries), 'Duplicate reference')
    return front + START, body, {int(n): v for n, v in entries}, inline_app


def ieee(main, appendix, apply):
    front, body, refs, inline_app = split(main)
    expected = list(range(1, len(refs) + 1))
    order = list(dict.fromkeys(ids(body)))
    extra_app = inline_app if inline_app else appendix
    require(sorted(order) == expected and set(ids(extra_app)) <= refs.keys(), 'Missing or orphaned citation')
    if not apply:
        require(order == expected, f'First appearance: {order}')
        return main, appendix, None
    mapping = dict(zip(order, expected))

    def change(text):
        result = CITE.sub(lambda m: f'[{mapping[int(m[1])]}]', text)
        require([refs[n] for n in ids(text)] == [refs[order[n-1]] for n in ids(result)], 'Changed citation target')
        return result

    bibliography = '\n\n'.join(f'[{mapping[n]}] {refs[n]}' for n in order)
    tail = ('\n\n---\n\n' + change(inline_app).lstrip()) if inline_app else ''
    result = front + change(body) + BIB + '\n\n' + bibliography + tail + '\n'
    return result, (appendix if inline_app else change(appendix)), mapping


def check_lists(main, app):
    body = START + main.split(START)[1]
    combined = body + ('\n' + app if app else '')
    toc = re.findall(r'^ *- (.+)$', main.split('# MỤC LỤC')[1].split('# DANH MỤC HÌNH')[0], re.M)
    headings = re.findall(r'^#{1,3} (.+)$', body, re.M)
    require([s.strip('*') for s in toc] == headings, 'Mục lục')
    for kind in ('Hình', 'Bảng'):
        caption = rf'(\*\*{kind} [1-6ABC]\.\d+\.\*\* .+)$'
        listed = re.findall('^- ' + caption, main, re.M)
        actual = re.findall('^' + caption, body, re.M)
        require(actual and listed == actual, kind)
        print(f'{kind}: {len(actual)}/{len(listed)}')
    print(f'Mục lục: {len(headings)}/{len(toc)}')
    images = re.findall(r'^!\[.*?\]\((.*?)\)', combined, re.M)
    require(len(images) == len(re.findall(r'^\*\*Hình ', combined, re.M)), 'Image count')
    for name in images:
        require((ROOT / name).is_file(), name)
    tables = rows = 0
    cols = None
    for n, line in enumerate((main + '\n' + app).splitlines(), 1):
        if not line.startswith('|'):
            cols = None
            continue
        cells = re.split(r'(?<!\\)\|', line)[1:-1]
        if cols is None:
            cols = len(cells)
            tables += 1
        require(line.endswith('|') and cols == len(cells) and cols > 0, f'Table row {n}: {line}')
        rows += 1
    print(f'Tables: {tables}, rows: {rows}, column errors: 0; images: {len(images)}')


def check_refs(main, app):
    text = main + '\n' + app
    targets = {
        'Chương': r'^# CHƯƠNG (\d+)\.', 'Mục': r'^#{2,3} ([A-C\d](?:\.\d+)+)\.',
        'Bảng': r'^\*\*Bảng ([A-C\d]\.\d+)\.', 'Hình': r'^\*\*Hình ([A-C\d]\.\d+)\.',
        'Công thức': r'\\tag\{(\d+\.\d+)\}', 'Phụ lục': r'^# PHỤ LỤC ([A-C])\.',
    }
    keys = {}
    for kind, regex in targets.items():
        found = re.findall(regex, text, re.M)
        require(found and len(set(found)) == len(found), f'Duplicate or empty {kind}')
        keys[kind] = set(found)
    keys['Phụ lục'].update(n for n in keys['Mục'] if n[0].isalpha())
    number = r'[A-C\d](?:\.\d+)*'
    pattern = r'\b(' + '|'.join(targets) + rf')\s+\(?({number})\)?(?:–\(?({number})\)?)?'
    counts = Counter()
    for kind, first, last in re.findall(pattern, text):
        for n in filter(None, [first, last]):
            require(n in keys[kind], f'Broken: {kind} {n}')
            counts[kind] += 1
    print('Cross-references:', dict(counts), 'broken: 0')
    bad = re.compile(r'`|—|ENS3|GĐ1|clean_11|\bHTTP\s*[:=]?\s*[1-5]\d\d\b|^\*\*[^*\n]+:\*\*', re.M)
    require(not bad.search(text), bad.findall(text))
    print('Forbidden markers: 0')


def compare(main, app, baseline):
    before = (baseline / MAIN.name).read_text()
    _, old_body, old_refs, old_inline_app = split(before)
    _, body, refs, inline_app = split(main)
    old_app = old_inline_app or (baseline / APPENDIX.name).read_text()
    app = inline_app or app
    # Author/title corrections keep the quoted publication title unchanged.
    def identity(entry):
        return entry.split('“')[-1].split('”')[0] if '“' in entry else entry.split('Accessed:')[0].split(' (accessed')[0].rstrip('. ')
    index = {identity(v): k for k, v in refs.items()}
    mapping = {k: index[identity(v)] for k, v in old_refs.items()}
    require(len(mapping) == len(old_refs) and set(mapping.values()) <= set(refs.keys()), 'Reference identity mismatch')
    require([mapping[k] for k in ids(old_app)] == ids(app), 'Appendix targets changed')
    require(not (Counter(mapping[k] for k in ids(old_body)) - Counter(ids(body))), 'Dropped citation')
    # Ignore bibliography metadata and HTTP status labels, not measurements.
    number = re.compile(r'(?<!\w)[+−-]?\d+(?:[.,]\d+)*(?:%|/\d+)?(?!\w)')
    def numbers(s):
        return Counter(number.findall(CITE.sub('', s)))
    require(not (numbers(before.split(BIB)[0]).keys() - numbers(main.split(BIB)[0] + app).keys()), 'Numeric value lost')
    removed = numbers(old_app).keys() - numbers(app).keys()
    codes = {'200','201','202','400','401','403','404','409','413','429','503','401/403','413/503','429/503'}
    require(not removed - codes, removed - codes)
    # Check multiplicity across both files so moving configuration to A is allowed.
    # Only repeated descriptions, the corrected TIMIT stage, a repeated A.7
    # cross-reference and the old inventory size may decrease outside HTTP labels.
    decreases = (numbers(before.split(BIB)[0]) + numbers(old_app)
                 - numbers(main.split(BIB)[0]) - numbers(app))
    allowed = Counter({'5.288': 2, '2.065': 2, '18.106': 1, '0,2292': 1, '7': 1, '39': 1})
    for label in codes:
        decreases.pop(label, None)
    require(not decreases - allowed, f'Unexpected numerical decrease: {decreases - allowed}')
    # Compare each original result row, preserving order, signs, precision and denominators.
    def rows(s):
        return Counter(tuple(number.findall(CITE.sub('', line))) for line in s.splitlines()
                       if line.startswith('|') and re.search(r'\d,\d|\d/\d|\d%', line))
    missing = rows(old_body.split('# CHƯƠNG 4.')[1]) - rows(body.split('# CHƯƠNG 4.')[1])
    # The old joint row is now split into integration and assistant checks.
    for line in old_body.splitlines():
        if line.startswith('| Tích hợp và đối kháng |'):
            missing.subtract(rows(line))
    require(not +missing, f'Changed result rows: {+missing}')
    require('| Tích hợp | 91/91' in body and '| Đối kháng ngoại tuyến | 20/20' in body,
            'Integration results')
    print(f'Baseline: {len(old_refs)} baseline identities preserved (total {len(refs)}), appendix citation sequence, numeric values and result rows OK')


def run():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--renumber', action='store_true')
    parser.add_argument('--baseline', type=Path, help='Folder with the original merged thesis or separate Markdown files')
    args = parser.parse_args()
    main_raw = MAIN.read_text()
    app_raw = '' if APP_START in main_raw else APPENDIX.read_text()
    main, app, mapping = ieee(main_raw, app_raw, args.renumber)
    ieee(main, app, False)
    _, body_checked, refs_checked, _ = split(main)
    print(f'IEEE: {len(refs_checked)}/{len(refs_checked)}, missing: 0, orphaned: 0; first appearances:', *dict.fromkeys(ids(body_checked)))
    check_lists(main, app)
    check_refs(main, app)
    if args.baseline:
        compare(main, app, args.baseline)
    if mapping and any(n != k for k, n in mapping.items()):
        with Path(__file__).with_name('ieee_mapping.csv').open('w', newline='') as out:
            writer = csv.writer(out, lineterminator='\n')
            writer.writerow(['old', 'new'])
            writer.writerows(sorted(mapping.items()))
        MAIN.write_text(main)
        if app_raw:
            APPENDIX.write_text(app)


if __name__ == '__main__':
    run()
