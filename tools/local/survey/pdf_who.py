"""Says for each PDF of a folder which program made it, by pdfinfo. Run with -I."""
import sys, subprocess, os, re
folder = sys.argv[1]
for name in sorted(os.listdir(folder)):
    if not name.lower().endswith('.pdf'): continue
    try:
        out = subprocess.run(['pdfinfo', os.path.join(folder, name)], capture_output=True, timeout=15).stdout.decode('utf-8', 'replace')
    except Exception as e:
        print(f'{name}\t(pdfinfo: {type(e).__name__})\t\t\t'); continue
    def field(key):
        m = re.search(rf'(?m)^{key}:\s*(.*)$', out)
        return (m.group(1).strip() if m else '').replace('\t', ' ')
    print('\t'.join([name, field('Creator'), field('Producer'), field('Pages'), field('Encrypted')]))
