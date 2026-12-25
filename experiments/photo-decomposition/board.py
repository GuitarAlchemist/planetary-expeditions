"""Only lays out existing lossless display previews; coefficient analysis is Go/std-lib."""
import json
from pathlib import Path
import sys
from PIL import Image, ImageDraw, ImageFont

out = Path(sys.argv[1])
recipe = json.loads((out/"recipe.json").read_text())
font = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 22)
large = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 32)
small = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 18)
source = Image.open(out/"source-decoded.png").convert("RGB")
# Fixed crop includes both prominent shadow edges and two previously selected soil samples.
crop = (900,800,1412,1080)
panelw,panelh=512,280
board=Image.new("RGB",(1600,1030),(24,25,29))
d=ImageDraw.Draw(board)
d.text((16,9),"PIA23727 | Décomposition multiscalaire du Sol 4",font=large,fill="white")
thumb=source.resize((416,250),Image.Resampling.LANCZOS)
board.paste(thumb,(16,51))
scale=416/source.width
d.rectangle((16+crop[0]*scale,51+crop[1]*scale,16+crop[2]*scale,51+crop[3]*scale),outline="#78d9e7",width=2)
for q in recipe["regions"]:
    qid=q["ID"];x=q["X"];y=q["Y"];r=q["Radius"]
    d.rectangle((16+(x-r)*scale,51+(y-r)*scale,16+(x+r)*scale,51+(y+r)*scale),outline="#efb96f" if q["Region"]=="soil" else "#90d6b0",width=2)
d.text((452,62),"Photo NASA déjà traitée pour l'affichage | RGB8",font=font,fill="white")
d.text((452,96),"Cadre cyan : même extrait natif pour les six panneaux.",font=font,fill="#78d9e7")
d.text((452,126),"Carrés ocre : six zones sol ; verts : six zones roche (choix manuels).",font=small,fill="#ddd")
d.text((452,166),"Mesure RMS des détails en codes de luminance affichée (sur 255)",font=font,fill="white")
m=recipe["metrics"]
for i,k in enumerate(("coarse_detail","intermediate_detail","fine_detail")):
    s=m[k]["soil_aggregate"]["rms_display_luma_codes"];r=m[k]["rock_aggregate"]["rms_display_luma_codes"]
    label=["Large échelle","Intermédiaire","Fine échelle"][i]
    d.text((452,200+i*26),f"{label}: sol {s:.2f} | roche {r:.2f}",font=small,fill="#e7e7e7")
panels=[
("source-decoded.png","1 | Photo décodée"),
("base-display.png","2 | Base lissée"),
("recomposed.png","6 | Recomposition exacte (0 erreur)"),
("coarse_detail-display.png","3 | Détail large (visuel ×2)"),
("intermediate_detail-display.png","4 | Détail intermédiaire (visuel ×4)"),
("fine_detail-display.png","5 | Détail fin (visuel ×4)")
]
for i,(name,label) in enumerate(panels):
    x=16+(i%3)*528;y=325+(i//3)*322
    d.text((x,y),label,font=font,fill="white")
    board.paste(Image.open(out/name).convert("RGB").crop(crop),(x,y+31))
d.text((16,977),"Base + 3 détails = pixels RGB originaux. Les ombres et arêtes produisent aussi du détail.",font=font,fill="white")
d.text((16,1005),"Coefficients PNG RGB16 signés conservés à part ; les contrastes affichés ici ne sont pas des matériaux.",font=small,fill="#dedede")
board.save(out/"contact-sheet.png")
