import sys, collections, re, hashlib, os
ADD = sys.argv[3].split(',') if len(sys.argv) > 3 and sys.argv[3] else []
pat = re.compile(r'(?:' + '|'.join(map(re.escape, ADD)) + r')=(?:True|False);') if ADD else None
cache = {}
def norm(root, h):
    k = (root, h)
    if k not in cache:
        t = open(os.path.join(root, 'blobs', h + '.txt')).read()
        if pat: t = pat.sub('', t)
        cache[k] = hashlib.sha256(t.encode()).hexdigest()
    return cache[k]
def load(root):
    d = collections.defaultdict(set)
    for line in open(os.path.join(root, 'capture.tsv')):
        kind, key, out, viol = line.rstrip('\n').split('\t')
        d[(kind, key)].add(out)
    return d
B, H = sys.argv[1], sys.argv[2]
base, head = load(B), load(H)
common = set(base) & set(head)
mism = [k for k in common if {norm(B, o) for o in base[k]} != {norm(H, o) for o in head[k]}]
print(f"common {len(common)} mismatches after normalization {len(mism)}")
names = collections.Counter()
for k in mism[:200]:
    a = open(os.path.join(B, 'blobs', sorted(base[k])[0] + '.txt')).read(); b = open(os.path.join(H, 'blobs', sorted(head[k])[0] + '.txt')).read()
    if pat: a = pat.sub('', a); b = pat.sub('', b)
    na = set(re.findall(r'([A-Za-z_]+)=', a)); nb = set(re.findall(r'([A-Za-z_]+)=', b))
    for n in nb - na: names['head+' + n] += 1
    for n in na - nb: names['base+' + n] += 1
print(names.most_common(40))
with open(os.path.join(H, 'mismatches.txt'), 'w') as f:
    for k in mism: f.write(f"{k[0]}\t{k[1]}\t{','.join(sorted(base[k]))}\t{','.join(sorted(head[k]))}\n")
