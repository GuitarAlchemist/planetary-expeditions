"""Presentation of actual renders, source, and the saved seed coefficients."""
import sys,json,runpy
from pathlib import Path
import numpy as np
from PIL import Image,ImageDraw,ImageFont,ImageEnhance,ImageOps
root=Path(sys.argv[1]);source=Path(sys.argv[2])
r=json.loads((root/'receipt.json').read_text())
recompose=runpy.run_path(str(Path(__file__).with_name('proto-sol3-lego-seeds.py')))['recompose']
W,H=1440,1190
board=Image.new('RGB',(W,H),(19,22,27));d=ImageDraw.Draw(board)
title=ImageFont.truetype('segoeui.ttf',32);label=ImageFont.truetype('segoeui.ttf',20);small=ImageFont.truetype('segoeui.ttf',16)
d.text((22,12),'SOL 3  /  Laboratory of measured terrain',font=title,fill='white')
d.text((23,51),'24 Lego geometry seeds  ·  2 measured levels  ·  1 mm illustrative terrain grid',font=label,fill='#e1b78d')
def panel(path,rect,caption,bright=1):
    x,y,w,h=rect
    im=Image.open(path).convert('RGB')
    if bright!=1:im=ImageEnhance.Brightness(im).enhance(bright)
    im=ImageOps.fit(im,(w,h),method=Image.Resampling.LANCZOS)
    board.paste(im,(x,y));d.text((x,y+h+3),caption,font=small,fill='white')
panel(source,(20,88,690,400),'NASA/JPL Mastcam-Z Sol 3 | source browse, brightened 2.14x',2.14)
panel(root/'lego-garden-overview.png',(730,88,690,400),'Blender Cycles | source-conditioned geometry, illustrative low Sun')
panel(root/'lego-garden-balanced.png',(20,528,690,400),'Same scene, brighter illustrative lighting; no albedo calibration')
panel(root/'tile-provenance.png',(730,528,690,400),'Green: observed bins; amber: inferred; dark: exterior')
# Small selection of actual signed-height seeds; each has independently scaled grayscale.
for k,idx in enumerate([0,3,7,11,12,15,19,23]):
    z=np.load(root/f'seed-{idx:02}.npz');levels=[]
    for j in range((len(z.files)-1)//3):levels.append(tuple(z[f'L{j}_{a}'] for a in range(3)))
    h=recompose(z['base'],levels);amp=max(1e-9,np.percentile(abs(h),98))
    g=np.uint8(np.clip(.5+h/(2*amp),0,1)*255)
    im=Image.fromarray(g).convert('RGB').resize((160,160),Image.Resampling.NEAREST)
    x=20+k*177;board.paste(im,(x,960))
    s=r['seeds'][idx];d.text((x,1125),f"{s['grid']}² | {s['height_rms_mm']:.2f} mm RMS",font=small,fill='#e7ded1')
d.text((22,1155),'Signed height preview; each seed scaled independently. Not albedo. Unknown rock backs are illustrative.',font=small,fill='#f6bf7b')
board.save(root/'lego-lab-board.jpg',quality=94)

