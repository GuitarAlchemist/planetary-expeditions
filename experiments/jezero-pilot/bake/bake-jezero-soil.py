"""Two deterministic seamless Blender look-dev material tiles for the local Jezero study."""
from pathlib import Path
from mathutils import noise,Vector
import math
import numpy as np

folder=Path.cwd()/'assets'; N=512
rng=np.random.default_rng(46042)
def box(a,n):
    return a.reshape(n//2,2,n//2,2,3).mean(axis=(1,3))
def saturate(x):return np.clip(x,0,1)
def srgb(x):return np.where(x<=.0031308,12.92*x,1.055*np.maximum(x,0)**(1/2.4)-.055)

def tile_blender(radius,phase,coarse):
    # Loop each axis through cosine/sine and interpolate a small periodic basis.
    # Blender's native Perlin variation defines the broad streaking, tiled bilaterally.
    g=np.empty((coarse,coarse),np.float32)
    for y in range(coarse):
        for x in range(coarse):
            sx=x/coarse*math.tau;sy=y/coarse*math.tau
            g[y,x]=noise.noise(Vector((radius*math.cos(sx)+phase,
               radius*math.sin(sx)+.55*math.cos(sy),radius*math.sin(sy))),noise_basis='PERLIN_ORIGINAL')
    xx,yy=np.meshgrid(np.arange(N)*coarse/N,np.arange(N)*coarse/N)
    xi,yi=xx.astype(int),yy.astype(int)
    x=xx-xi;y=yy-yi;x=x*x*(3-2*x);y=y*y*(3-2*y)
    return (1-y)*((1-x)*g[yi,xi]+x*g[yi,(xi+1)%coarse])+y*((1-x)*g[(yi+1)%coarse,xi]+x*g[(yi+1)%coarse,(xi+1)%coarse])

broad=tile_blender(3.4,46,64)
mid=tile_blender(9.5,124,128)
dense=rng.standard_normal((N,N)).astype(np.float32)
specks=saturate((dense-1.32)*.35)
grain=(dense+np.roll(dense,1,axis=0)+np.roll(dense,1,axis=1))/3
albedos=[]; props=[]
for name in ['dust','rock']:
    if name=='dust':
        color=np.array([.206,.081,.034])*np.clip(1+.35*broad+.23*mid+.12*grain-.68*specks,.50,1.33)[...,None]
        height=saturate(.50+.10*broad+.13*mid+.13*grain+.34*specks)
        rough=saturate(.88+.07*mid+.055*grain)
    else:
        veins=saturate(1-abs(broad+.24*mid)*9)**2
        color=np.array([.105,.050,.026])*np.clip(.95+.47*mid+.19*grain+.59*veins-.5*specks,.44,1.7)[...,None]
        height=saturate(.46+.19*broad+.25*mid+.17*grain+.25*veins)
        rough=saturate(.80+.15*broad-.10*veins)
    albedos.append(saturate(color));props.append(np.stack((height,rough,np.zeros_like(rough)),axis=2))
for name,layers,encode in [('albedo',albedos,True),('data',props,False)]:
    size=N
    with (folder/f'jezero-soil-{name}.rgba').open('wb') as f:
        while True:
            for l in layers:
                rgb=np.rint(255*saturate(srgb(l) if encode else l)).astype(np.uint8)
                f.write(np.concatenate((rgb,np.full((size,size,1),255,np.uint8)),axis=2).tobytes())
            if size==1:break
            layers=[box(l,size) for l in layers];size//=2
print("Dust + basalt, 512px periodic tiles, full mips, no source imagery redistribution.")
