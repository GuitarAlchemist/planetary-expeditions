"""Bake a small roughness-indexed HDR environment for the virtual Mars scene.
An analytic approximation of the Cycles sky colors, not measured radiance.
"""
from pathlib import Path
import math
import numpy as np

N=128
rough_values=[0.0,.2,.4,.6,.8,1.0]
def normalize(a):
    return a/np.maximum(np.linalg.norm(a,axis=-1,keepdims=True),1e-10)
def mix(a,b,t): return a+(b-a)*t[...,None]
def env(direction):
    y=direction[...,1]
    horizon=np.array([.69,.40,.27],np.float32)
    zenith=np.array([.29,.16,.11],np.float32)
    soil=np.array([.14,.065,.031],np.float32)
    angle=np.clip(np.maximum(y,0)**.34/.82,0,1)
    upper=mix(horizon,zenith,angle)*.58
    low=np.clip((-y)/.54,0,1)**.46
    lower=mix(horizon*.41,soil,low)
    return np.where((y>=0)[...,None],upper,lower)

u,v=np.meshgrid((np.arange(N)+.5)/N,(np.arange(N)+.5)/N)
yaw=(u-.5)*(2*np.pi); pitch=(.5-v)*np.pi
normal=np.stack((np.cos(pitch)*np.cos(yaw),np.sin(pitch),np.cos(pitch)*np.sin(yaw)),axis=-1).astype(np.float32)
up=np.zeros_like(normal);up[...,1]=1
# At cell centres cos(pitch) is nonzero even adjacent to the poles.
right=normalize(np.cross(up,normal)); bitangent=np.cross(normal,right)
def radical_inverse(i):
    return sum(((i>>j)&1)*2**(-j-1) for j in range(8))
out=[]
for rough in rough_values:
    if rough==0:
        color=env(normal)
    else:
        a=rough*rough; a2=a*a
        accum=np.zeros_like(normal); weights=np.zeros(normal.shape[:2],np.float32)
        for i in range(96):
            u=(i+.5)/96.; v=radical_inverse(i)
            phi=2*np.pi*v
            cosH=math.sqrt((1-u)/(1+(a2-1)*u)); sinH=math.sqrt(max(0,1-cosH*cosH))
            half=right*(sinH*np.cos(phi))+bitangent*(sinH*np.sin(phi))+normal*cosH
            ray=2*cosH*half-normal
            weight=np.clip(np.sum(ray*normal,axis=-1),0,1)
            accum+=env(ray)*weight[...,None]; weights+=weight
        color=accum/np.maximum(weights[...,None],1e-6)
    out.append(np.concatenate((color,np.ones((N,N,1),np.float32)),axis=2))
np.stack(out).astype('<f2').tofile(Path('assets')/'jezero-environment.rgba16')
assert np.max(np.abs(out[0]-out[-1]))>.05
print("Six environment layers, 128 square, roughness 0...1; half-float linear radiance.")
