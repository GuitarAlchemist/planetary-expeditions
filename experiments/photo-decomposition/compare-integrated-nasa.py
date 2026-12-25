"""Compare real NASA reference crops with actual integrated Vulkan images.
Presentation only: no claims of matching pose, exposure, or physical pixel scale.
"""
import argparse
import hashlib
import json
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont,ImageOps

p=argparse.ArgumentParser(description=__doc__)
for k in ("nasa","selfie","walk","panorama","robots","out"):p.add_argument("--"+k,type=Path,required=True)
a=p.parse_args()
a.out.mkdir(parents=True,exist_ok=False)
title=ImageFont.truetype("segoeui.ttf",27)
label=ImageFont.truetype("segoeui.ttf",19)
small=ImageFont.truetype("segoeui.ttf",17)
board=Image.new("RGB",(1600,1605),(19,23,30));d=ImageDraw.Draw(board)
d.text((12,8),"Jezero | Photos NASA vs notre rendu Vulkan",font=title,fill="white")
d.text((12,47),"Cadrages, sols et expositions différents : comparaison qualitative, pas reconstruction pixel à pixel.",font=small,fill="white")
rows=[
    ("Sol 4 | répartition et volume des roches",
     a.nasa/"Sol4-PIA23727.jpg",(500,560,1550,1130),"NASA PIA23727 · Mastcam-Z",
     a.walk,(40,110,760,590),"Planetary · promenade expérimentale"),
    ("Sol 1152 | relief lointain et poussière",
     a.nasa/"Sol1152-PIA26335.jpg",(1300,0,2450,300),"NASA PIA26335 · Neretva Vallis",
     a.panorama,(0,0,1280,410),"Planetary · Jezero, vue embarquée"),
    ("Sol 46 | matériaux et ombres des robots",
     a.selfie,None,"NASA PIA24542 · selfie WATSON",
     a.robots,None,"Planetary · rover et Ingenuity")
]
receipt={"status":"ADVISORY_ONLY","rows":[],"credit":"NASA/JPL-Caltech/ASU/MSSS (Mastcam-Z), NASA/JPL-Caltech/MSSS (WATSON)",
         "sources":["https://www.jpl.nasa.gov/images/pia23727-perseverances-mastcam-z-first-high-resolution-panorama/",
                    "https://science.nasa.gov/photojournal/perseverances-view-of-neretva-vallis-river-channel/",
                    "https://science.nasa.gov/photojournal/perseverances-selfie-with-ingenuity/"],
         "limits":"Display-processed photos, unmatched camera, lighting, exposure and ground location. No albedo or quantitative realism claim."}
for i,(heading,nasa,ncrop,nlabel,sim,scrop,slabel) in enumerate(rows):
    y=85+490*i
    d.text((12,y),heading,font=label,fill=(247,191,131))
    record=[]
    for j,(path,crop,caption) in enumerate(((nasa,ncrop,nlabel),(sim,scrop,slabel))):
        x=12+794*j
        d.text((x,y+33),caption,font=label,fill="white")
        frame=Image.open(path).convert("RGB")
        crop=crop or (0,0,frame.width,frame.height)
        if not (0<=crop[0]<crop[2]<=frame.width and 0<=crop[1]<crop[3]<=frame.height):raise ValueError("Crop outside source")
        frame=ImageOps.contain(frame.crop(crop),(782,425))
        board.paste(frame,(x+(782-frame.width)//2,y+60+(425-frame.height)//2))
        record.append({"source":path.name,"sha256":hashlib.sha256(path.read_bytes()).hexdigest(),"crop":crop})
    receipt["rows"].append({"heading":heading,"nasa":record[0],"sim":record[1]})
d.text((12,1575),"Photos: NASA/JPL-Caltech/ASU/MSSS (Mastcam-Z); NASA/JPL-Caltech/MSSS (WATSON).",font=small,fill="white")
out=a.out/"nasa-vs-jezero-board.jpg";board.save(out,quality=95)
receipt["board_sha"]=hashlib.sha256(out.read_bytes()).hexdigest()
(a.out/"receipt.json").write_text(json.dumps(receipt,indent=2))
print(json.dumps(receipt,indent=2))
