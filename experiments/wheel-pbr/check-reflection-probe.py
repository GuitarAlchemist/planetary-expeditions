"""CPU witness for the *local* illustrative probe. Does not use NASA pixels or a GPU."""
import argparse
import hashlib
import struct
from math import asin, floor, pi
from pathlib import Path


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('probe', type=Path)
    args = cli.parse_args()
    payload = args.probe.read_bytes()
    n = 128
    assert len(payload) == 6*n*n*8
    # Bake is azimuthally symmetric in expectation. Average the row to avoid
    # attributing azimuthal variation from its finite quadrature to real objects.
    def sample(y, rough):
        row = min(n-1, max(0, n*(0.5-asin(y)/pi)-0.5))
        level = min(5, max(0, 5*rough))
        def color(layer, j):
            offset = (layer*n*n+j*n)*8
            return sum(struct.unpack_from('<e', payload, offset+x*8)[0] for x in range(n))/n
        y0 = floor(row); k = floor(level)
        def bilinear(layer):
            a=color(layer,y0);b=color(layer,min(y0+1,n-1))
            return a+(row-y0)*(b-a)
        return bilinear(k)+(level-k)*(bilinear(min(k+1,5))-bilinear(k))
    # Analytic bake red at zenith and nadir, not measured Mars photometry.
    assert abs(sample(1,0)-.29*.58)<.002 and abs(sample(-1,0)-.14)<.002
    # Positive finite HDR channels, unit opacity, no extra emitted/sun lobe.
    for r,g,b,a in struct.iter_unpack('<4e',payload):
        assert all(0<=c<=1 for c in (r,g,b)) and a==1
    # Interpolation must retain the convex hull of the two surrounding layers.
    for y in (-1,-.5,-.05,0,.05,.5,1):
        for rough in (.08,.27727,.3,.4,.73,1):
            k=floor(5*rough)
            a,b=sorted((sample(y,k/5),sample(y,min(5,k+1)/5)))
            assert a-1e-8<=sample(y,rough)<=b+1e-8
    def contrast(rough):
        return sample(.055,rough)-sample(-.30,rough)
    assert contrast(.27727)>.025 and abs(contrast(1))<abs(contrast(.27727))
    print('PASS six finite GGX layers; analytic poles; 42 angular/roughness bounds')
    print(f'Linear-red sky/ground contrast: aluminum roughness .27727 = {contrast(.27727):.5f}; roughness 1 = {contrast(1):.5f}.')
    print(f'probe sha256={hashlib.sha256(payload).hexdigest()}')


if __name__=='__main__':
    main()

