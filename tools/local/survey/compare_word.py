"""Holds what the reader of the hub took out of each Word file against the text that stands in
the parts of the file, read another way: every w:t of the document, the footnotes and the
endnotes, by the XML parser of Python. Run with -I. The files are a public corpus."""
import sys, zipfile, re, collections
import xml.etree.ElementTree as ET
W = ('{http://schemas.openxmlformats.org/wordprocessingml/2006/main}', '{http://purl.oclc.org/ooxml/wordprocessingml/main}')
MC = '{http://schemas.openxmlformats.org/markup-compatibility/2006}'
def raw_words(path):
    z = zipfile.ZipFile(path)
    names = {n.lower(): n for n in z.namelist()}
    out = {}
    for part in ('word/document.xml', 'word/footnotes.xml', 'word/endnotes.xml', 'word/header1.xml', 'word/footer1.xml', 'word/comments.xml'):
        if part not in names: continue
        try:
            root = ET.fromstring(z.read(names[part]))
        except Exception as e:
            out[part] = None; continue
        pieces = []
        def walk(el):
            tag = el.tag
            if tag == MC + 'Fallback':
                return  # the second copy of a content that is there twice
            local = tag.split('}')[-1]
            word = tag.startswith(W)
            if word and local == 't':
                pieces.append(el.text or '')
            elif word and local in ('tab', 'ptab', 'br', 'cr'):
                pieces.append(' ')
            elif word and local == 'noBreakHyphen':
                pieces.append('-')
            elif word and local in ('p', 'txbxContent'):
                pieces.append('\n')
            for child in el: walk(child)
            if word and local == 'p':
                pieces.append('\n')
        walk(root)
        words = ''.join(pieces).split()
        out[part] = words
    return out
rows = [l.rstrip('\n').split('\t') for l in open(sys.argv[1], encoding='utf-8', errors='replace')]
folder, texts = sys.argv[2], sys.argv[3]
for r in rows:
    if len(r) != 7 or 'Microsoft' not in r[1]: continue
    name, state = r[0], r[2]
    try:
        raw = raw_words(folder + '/' + name)
    except Exception as e:
        print(f'{name}\t{state}\tRAW NOT READ {type(e).__name__}'); continue
    body = (raw.get('word/document.xml') or []) + (raw.get('word/footnotes.xml') or []) + (raw.get('word/endnotes.xml') or [])
    got = []
    if state in ('READ', 'NO TEXT'):
        got = open(texts + '/' + name + '.txt', encoding='utf-8').read().split()
    cb, cg = collections.Counter(body), collections.Counter(got)
    missing = sum((cb - cg).values()); extra = sum((cg - cb).values())
    other = {k: len(v or []) for k, v in raw.items() if k not in ('word/document.xml', 'word/footnotes.xml', 'word/endnotes.xml') and v}
    print(f'{name}\t{state}\tbody words {len(body)}\treader words {len(got)}\tmissing {missing}\textra {extra}\tother parts {other}')
