"""仅为本项目文档验版：用bundled pypdfium2渲染已有PDF。"""
from pathlib import Path
import sys
import pypdfium2 as pdfium
path = Path(sys.argv[1]).resolve()
pdf = pdfium.PdfDocument(path)
print('pages:',len(pdf))
for i,page in enumerate(pdf):
    page.render(scale=1.5).to_pil().save(path.parent / f'page-{i+1}.png')
