from pathlib import Path
from PIL import Image,ImageDraw,ImageFont,ImageEnhance
import json
import sys
a=Path(sys.argv[1])
r=json.loads((a/'receipt.json').read_text())
W,H=824,600
board=Image.new('RGB',(W*2+44,H*2+180),(20,25,31))
d=ImageDraw.Draw(board)
title=ImageFont.truetype('segoeui.ttf',27);small=ImageFont.truetype('segoeui.ttf',19)
d.text((18,12),'Sol 3 | Reconstruction NASA par geometrie mesuree',font=title,fill='white')
for k,(fn,label) in enumerate([('nasa-source.png','NASA Mastcam-Z | exposition +1.1 EV pour lire les details'),('dense-neutral.png','742 914 triangles NASA | materiau neutre, soleil illustratif'),('coarse-neutral.png','43 918 triangles NASA | meme camera et lumiere'),('dense-novel-relit.png','Geometrie dense | autre vue, autre lumiere')]):
    im=Image.open(a/fn).convert('RGB')
    if k==0:im=ImageEnhance.Brightness(im).enhance(2.14)
    x=14+(k%2)*(W+16);y=66+(k//2)*(H+50);board.paste(im,(x,y))
    d.text((x,y+H+4),label,font=small,fill='white')
d.text((18,H*2+125),'Les trous gris sont des donnees absentes, pas des cratères. 75.35 % des cellules fines supportees.',font=small,fill='#f6bf7b')
board.save(a/'nasa-mesh-comparison.jpg',quality=93)

