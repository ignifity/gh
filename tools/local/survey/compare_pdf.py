"""Holds the words the reader of the hub took out of a PDF against the words pdftotext takes
out of it. The two put the words of a page in their own order, so the words are counted, not
their order. Run with -I."""
import sys, subprocess, os, collections, unicodedata, re
tsv, folder, texts = sys.argv[1], sys.argv[2], sys.argv[3]
names = set(l.strip() for l in open(sys.argv[4], encoding='utf-8')) if len(sys.argv) > 4 else None
def words(text):
    text = unicodedata.normalize('NFKC', text).replace('­', '')
    return re.findall(r'[^\W_]+', text, flags=re.UNICODE)
for line in open(tsv, encoding='utf-8', errors='replace'):
    r = line.rstrip('\n').split('\t')
    if len(r) != 7 or (names is not None and r[0] not in names): continue
    name, state = r[0], r[2]
    try:
        other = subprocess.run(['pdftotext', '-q', os.path.join(folder, name), '-'], capture_output=True, timeout=60).stdout.decode('utf-8', 'replace')
    except Exception as e:
        print(f'{name}\t{state}\tpdftotext: {type(e).__name__}'); continue
    theirs = collections.Counter(words(other))
    mine = collections.Counter(words(open(os.path.join(texts, name + '.txt'), encoding='utf-8').read())) if state in ('READ', 'NO TEXT') else collections.Counter()
    n_theirs, n_mine = sum(theirs.values()), sum(mine.values())
    missing, extra = sum((theirs - mine).values()), sum((mine - theirs).values())
    print(f'{name}\t{state}\tpdftotext words {n_theirs}\treader words {n_mine}\tmissing {missing}\textra {extra}\t{r[4][:90]}')
