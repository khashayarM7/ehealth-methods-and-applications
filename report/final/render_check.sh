HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="${TMPDIR:-/tmp}/final_report_out"
rm -rf "$OUT" && mkdir -p "$OUT" && python3 "$HERE/build_final_report.py" "$HERE/img" "$OUT/Final_Report.docx" && cd "$OUT" && soffice --headless --convert-to pdf Final_Report.docx >/dev/null 2>&1; pdfinfo Final_Report.pdf | grep Pages; pdftoppm -r ${1:-50} -png Final_Report.pdf pg && python3 -c "
import glob
from PIL import Image
fs=sorted(glob.glob('pg-*.png')); ims=[Image.open(f) for f in fs]
w=ims[0].width; h=ims[0].height; cols=5; rows=(len(ims)+cols-1)//cols
o=Image.new('RGB',(cols*w,rows*h),'grey')
for k,i in enumerate(ims): o.paste(i,((k%cols)*w,(k//cols)*h))
o.save('sheet.png')"
