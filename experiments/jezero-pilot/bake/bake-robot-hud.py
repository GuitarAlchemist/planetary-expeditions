"""Build compact antialiased screen-space cards with Windows' installed Segoe UI."""
from pathlib import Path
import struct
from PIL import Image, ImageDraw, ImageFont

dst=Path('assets')/'hud'
dst.mkdir(exist_ok=True)
font_path=Path('C:/Windows/Fonts')
def font(name, size):return ImageFont.truetype(str(font_path/name),size)
title=font('segoeuib.ttf',21); small=font('segoeui.ttf',15); hint=font('segoeui.ttf',14)
fg='#f2e9e0'; subtle='#dac7bb'; accent='#ffc894'; bg='#201b23'
states={
 'exhibit':('JEZERO  /  SOL 46','Perseverance et Ingenuity','Scène illustrative · relief HiRISE',None),
 'parked':('JEZERO  /  INGENUITY','Au sol · F pour décoller','V : changer de caméra en vol',None),
 'chase-manual':('INGENUITY  /  POURSUITE','Pilotage manuel','WASD / ZQSD : avancer et glisser · Espace / C : altitude','Clic droit : orbite · V : vue embarquée · Échap : poser'),
 'chase-survey':('INGENUITY  /  POURSUITE','Survol auto · bouge pour reprendre la main','WASD / ZQSD · Espace / C · Q / E ou ← / →','Clic droit : orbite · V : vue embarquée · Échap : poser'),
 'onboard-manual':('INGENUITY  /  VUE EMBARQUÉE','Pilotage manuel','WASD / ZQSD : avancer et glisser · Espace / C : altitude','Flèches : virer · V : poursuite · Échap : poser'),
 'onboard-survey':('INGENUITY  /  VUE EMBARQUÉE','Survol auto · bouge pour reprendre la main','WASD / ZQSD · Espace / C · Q / E ou ← / →','V : poursuite · Échap : poser'),
 'landing':('INGENUITY  /  ATTERRISSAGE','Descente vers le sol','La vue au sol revient après la pose',None),
 'scope':('JEZERO  /  TÉLESCOPE','Instrument fixe · panorama illustratif','Molette / + − : grossissement de 6× à 1000×',None),
}

for name,(a,b,c,d) in states.items():
    im=Image.new('RGB',(400,105 if d else 85),bg)
    dr=ImageDraw.Draw(im)
    dr.rectangle((0,0,3,im.height),fill=accent)
    for text,f in [(a,title),(b,small),(c,hint)]+([(d,hint)] if d else []):
        assert f.getbbox(text)[2]<im.width-25,(name,text)
    dr.text((14,5),a,fill=accent,font=title)
    dr.text((14,34),b,fill=fg,font=small)
    dr.text((14,58),c,fill=subtle,font=hint)
    if d:dr.text((14,79),d,fill=subtle,font=hint)
    spans=[]
    for y in range(im.height):
        start=0; color=im.getpixel((0,y))
        for x in range(1,im.width+1):
            if x==im.width or im.getpixel((x,y))!=color:
                spans.append(struct.pack('<HHHBBB',start,y,x-start,*color))
                if x<im.width:start=x;color=im.getpixel((x,y))
    (dst/f'{name}.rle').write_bytes(b''.join(spans))
    im.save(dst/f'{name}.png')
print(f'{len(states)} antialiased French HUD states.')
