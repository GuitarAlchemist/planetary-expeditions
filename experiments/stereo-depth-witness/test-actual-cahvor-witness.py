import runpy, unittest
from pathlib import Path
import numpy as np

api=runpy.run_path(str(Path(__file__).with_name("actual-cahvor-witness.py")))
Camera=api["Camera"]

def camera(center,radial):
    c=Camera.__new__(Camera)
    c.c=np.array(center,dtype=float)
    c.a=c.o=np.array([0.,0.,1.])
    c.h=np.array([100.,0.,0.])
    c.v=np.array([0.,100.,0.])
    c.r=np.array(radial,dtype=float)
    return c

class CameraWitness(unittest.TestCase):
    def test_pinhole_projection(self):
        c=camera([0,0,0],[0,0,0])
        np.testing.assert_allclose(c.project(np.array([1.,.5,10.])),[10,5],atol=1e-12)
        np.testing.assert_allclose(c.ray([10,5]),api["norm"](np.array([1.,.5,10.])),atol=1e-12)
    def test_radial_formula(self):
        c=camera([0,0,0],[.01,.2,.3])
        q=.1
        expected=100*q*(1+.01+.2*q*q+.3*q**4)
        np.testing.assert_allclose(c.project(np.array([q,0.,1.])),[expected,0],atol=1e-12)
        np.testing.assert_allclose(c.ray([expected,0]),api["norm"](np.array([q,0.,1.])),atol=1e-12)
    def test_known_world_triangulation(self):
        l=camera([0,0,0],[0,0,0]);r=camera([.24,0,0],[0,0,0])
        # Independently computed px=(10,5) and right px=(6,5) for P=(.6,.3,6).
        point,t,u,gap=api["triangulate"](l,r,[10,5],[6,5])
        np.testing.assert_allclose(point,[.6,.3,6],atol=1e-10)
        self.assertGreater(min(t,u),0); self.assertLess(gap,1e-10)
    def test_mismatched_data_rejected(self):
        l=camera([0,0,0],[0,0,0]);r=camera([.24,0,0],[0,0,0])
        for c in (l,r):
            c.label_sha=c.image_sha="not-the-verified-pair"
        with self.assertRaisesRegex(ValueError,"hashes"):
            api["metadata"](l,r)

if __name__=="__main__": unittest.main()
