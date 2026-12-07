import hashlib, json, os, shutil, subprocess, sys, time
sys.path.insert(0, os.path.dirname(__file__))
from mutations import MUTANTS
tree, out = sys.argv[1], sys.argv[2]
only = set(sys.argv[3].split(',')) if len(sys.argv) > 3 and sys.argv[3] else None

def manifest(root):
    result = {}
    for d, dirs, files in os.walk(root):
        dirs[:] = [x for x in dirs if x not in ('bin', 'obj', '.git')]
        for f in files:
            p = os.path.join(d, f)
            result[os.path.relpath(p, root)] = hashlib.sha256(open(p, 'rb').read()).hexdigest()
    return result

before = manifest(tree)
results = json.load(open(out)) if os.path.exists(out) else {}
backup = os.path.join(os.path.dirname(out), 'backup')
os.makedirs(backup, exist_ok=True)
for mid, rel, edits, modules, what in MUTANTS:
    if only and mid not in only:
        continue
    target = os.path.join(tree, rel)
    saved = os.path.join(backup, mid + '_' + os.path.basename(rel))
    shutil.copy2(target, saved)
    record = {'file': rel, 'what': what, 'modules': modules}
    started = time.time()
    try:
        s = open(target).read()
        for old, new in edits:
            if s.count(old) != 1:
                raise RuntimeError(f'{mid}: pattern occurs {s.count(old)} times: {old[:60]!r}')
            s = s.replace(old, new)
        open(target, 'w').write(s)
        failed, totals, outcome = [], [], 'survived'
        for module in modules:
            try:
                p = subprocess.run(['./scripts/agent', 'test', module], cwd=tree, capture_output=True, text=True, timeout=1500)
            except subprocess.TimeoutExpired:
                outcome = 'timeout'
                break
            text = p.stdout + p.stderr
            open(os.path.join(os.path.dirname(out), 'logs', f'{mid}-{module}.log'), 'w').write(text)
            if ' error CS' in text and 'Total:' not in text:
                outcome = 'compile error'
                break
            failed += sorted({l.strip().replace(' [FAIL]', '') for l in text.splitlines() if l.rstrip().endswith('[FAIL]')})
            totals += [l.strip() for l in text.splitlines() if 'Total:' in l]
            if p.returncode != 0 and not failed:
                outcome = f'error exit {p.returncode}'
        if outcome == 'survived' and failed:
            outcome = 'killed'
        record.update(outcome=outcome, failed=failed, totals=totals)
    except Exception as e:
        record.update(outcome='harness error', error=str(e))
    finally:
        shutil.copy2(saved, target)
        after = manifest(tree)
        record['restored'] = after == before
        record['seconds'] = round(time.time() - started)
    results[mid] = record
    json.dump(results, open(out, 'w'), indent=1)
    print(mid, record['outcome'], len(record.get('failed', [])), 'restored' if record['restored'] else 'NOT RESTORED', flush=True)
    if not record['restored']:
        sys.exit('manifest differs after restore')
