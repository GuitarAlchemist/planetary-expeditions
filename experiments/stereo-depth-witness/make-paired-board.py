import json,sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
root=Path(sys.argv[1])
r=json.loads((root/"receipt.json").read_text())
imgs=[Image.open(root/(n+"-rectified-witness.png")).convert("RGB") for n in ("left","right")]
pad=20;w=1680;h=790
board=Image.new("RGB",(w,h),(22,24,27))
g=ImageDraw.Draw(board)
font=lambda size:ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf",size)
g.text((20,10),"Jezero • Sol 4 | Calibrated Mastcam-Z sparse stereo",font=font(29),fill="white")
g.text((20,50),"Actual RAD browse images rectified with both CAHVOR labels  •  Baseline 24.365 cm  •  3 / 525 strict matches",font=font(21),fill=(202,208,217))
colors=["#F7CF68","#79D8F4","#F3A4D3"]
for k,im in enumerate(imgs):
    ox=20+k*840;oy=104
    board.paste(im,(ox,oy))
    g.text((ox,78),("LEFT • 21:31:34.019 UTC" if k==0 else "RIGHT • 21:31:40.012 UTC"),font=font(18),fill="white")
    for i,row in enumerate(r["matches"]):
        x,y=row["rectified_left" if k==0 else "rectified_right"];x+=ox;y+=oy
        color=colors[i]
        g.ellipse((x-9,y-9,x+9,y+9),outline=color,width=3)
        # separate labels for distinct points, avoiding overlap
        label=f"{i+1}";g.rectangle((x-11,y-35,x+13,y-13),fill=(20,20,20));g.text((x-5,y-37),label,font=font(21),fill=color)
for i,row in enumerate(r["matches"]):
    z=row["depth_forward_m"];lo,hi=row["quantization_range_m"]
    g.text((20+i*550,716),f"{i+1}  ≈ {z:.1f} m   [{lo:.1f}–{hi:.1f} m]",font=font(22),fill=colors[i])
g.text((20,755),"Brackets: ±1 rectified-pixel quantization only. No independent NASA XYZ or full calibration uncertainty; not a scene reconstruction.",font=font(19),fill=(202,208,217))
board.save(root/"paired-board.png")
