import hashlib,json,sys
from pathlib import Path
import numpy as np
models=[('Phobos','IAU_PHOBOS','PHOBOS_K275_DLR_V02.OBJ','64386cfd6bec67348ce1e597332bbb9295a9607805fdaa377e174c471e9bd1ec'),('Deimos','IAU_DEIMOS','DEIMOS_K005_THO_V02.OBJ','6a6159393c27be5b9b7d39c8ce9966cc949cd2a4184f867ea49313e0484f95fd')]
def rms_local(points):
 centered=points-points.mean(axis=0);_,_,vh=np.linalg.svd(centered,full_matrices=False)
 return float(np.sqrt(np.mean((centered@vh[-1])**2)))
def self_test():
 plane=np.array([(0,0,1),(1,0,2),(0,1,2),(1,1,3)],float)
 assert rms_local(plane)<1e-12
 plane[3,2]+=1
 assert rms_local(plane)>.01
 print('PASS native mesh local plane: slope and nonplanarity')
def analyze(root,body,frame,name,expected):
 raw=(root/name).read_bytes()
 if hashlib.sha256(raw).hexdigest()!=expected:raise ValueError('unbound shape')
 points=[];faces=[]
 for line in raw.decode('ascii').splitlines():
  p=line.split()
  if not p or p[0].startswith('#'):continue
  if len(p)!=4:raise ValueError('unexpected OBJ row')
  if p[0]=='v': points.append([float(v)*1000 for v in p[1:]])
  elif p[0]=='f':faces.append([int(v)-1 for v in p[1:]])
  else:raise ValueError('unexpected OBJ record')
 points=np.asarray(points);faces=np.asarray(faces)
 if not np.isfinite(points).all() or faces.min()<0 or faces.max()>=len(points):raise ValueError('invalid geometry')
 edges=np.unique(np.sort(np.concatenate([faces[:,[0,1]],faces[:,[1,2]],faces[:,[0,2]]]),axis=1),axis=0)
 sizes=np.linalg.norm(points[edges[:,0]]-points[edges[:,1]],axis=1)
 if not np.isfinite(sizes).all() or np.any(sizes<=0):raise ValueError('invalid lengths')
 # No dense adjacency object is needed: 256 exact native one-ring lookups.
 residual=[]
 for i in np.unique(np.linspace(0,len(points)-1,min(256,len(points)),dtype=int)):
  connected=edges[np.any(edges==i,axis=1)].ravel();neighbors=np.unique(np.append(connected,i))
  if len(neighbors)<3:continue
  residual.append(rms_local(points[neighbors]))
 return dict(body=body,frame=frame,units='m',method='native OBJ one-ring, no generated sampling',source=name,source_sha256=expected,vertices=len(points),triangles=len(faces),unique_edges=len(edges),edge_m_p05_med_p95=np.percentile(sizes,[5,50,95]).tolist(),plane_support_centers=len(residual),plane_rms_m_p05_med_p95=np.percentile(residual,[5,50,95]).tolist(),status='OBSERVED_NATIVE_SCALE',material='NOT_MEASURED',microrelief='NOT_MEASURED',world_registration='NOT_MEASURED')
self_test()
if sys.argv[1:] == ['--self-test']:sys.exit(0)
if len(sys.argv)!=3:raise SystemExit('usage: world-portability.py source-folder output-json')
root=Path(sys.argv[1]);out=Path(sys.argv[2]);report={'schema':'planetary-geometry-observations/1','bodies':[analyze(root,*m) for m in models],'limit':'Different native spatial support, not comparative material or surface roughness. No near-ground measured details.'};out.write_text(json.dumps(report,indent=2));print(json.dumps(report,indent=2))
