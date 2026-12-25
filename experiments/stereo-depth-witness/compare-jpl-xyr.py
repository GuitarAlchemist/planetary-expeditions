"""Independent operational stereo reference, no fitting or search around witnesses."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import xml.etree.ElementTree as ET

import numpy as np

api = runpy.run_path(str(Path(__file__).with_name('actual-cahvor-witness.py')))
fields, value, sha = api['fields'], api['value'], api['sha']
EXPECTED = {
    'label': '5086c25687aa2048928ca274e2098fccf9e1bb9c6275face3dfd9c95cd9fd302',
    'image': '81fd433e20c1d106c2b67fc65fd7976fb643a91f1ab972c98c8d91bb8bf04bbf',
    'witness': '956f6be62b493f21fec4ee4bc559340b663cf59e21c517a6172850eec85f07af',
}


def decode(root, raw):
    """Read an explicitly labeled raw BSQ array; zero triple, not zero component, is missing."""
    array = fields(root, 'Array_3D_Image')[0]
    axes = sorted(fields(array, 'Axis_Array'), key=lambda e: int(value(e, 'sequence_number')))
    if [value(e, 'axis_name') for e in axes] != ['Band', 'Line', 'Sample']:
        raise ValueError('Expected BSQ axis order')
    if value(array, 'axis_index_order') != 'Last Index Fastest' or value(array, 'data_type') != 'IEEE754MSBSingle':
        raise ValueError('Expected big-endian float BSQ')
    if float(value(array, 'missing_constant')) != 0 or float(value(array, 'invalid_constant')) != 0:
        raise ValueError('Unexpected missing-value convention')
    dims = tuple(int(value(e, 'elements')) for e in axes)
    offset = int(value(array, 'offset'))
    if dims[0] != 3 or offset < 0 or len(raw) != offset + 4 * np.prod(dims):
        raise ValueError('Unexpected array size')
    points = np.frombuffer(raw, dtype='>f4', offset=offset).reshape(dims).transpose(1, 2, 0).astype(np.float64)
    valid = np.isfinite(points).all(axis=2) & np.any(points != 0, axis=2)
    return points, valid


def sample(points, valid, xy):
    """Report fixed nearest/bilinear support, never hole-fill or choose a nearby match."""
    x, y = map(float, xy)
    ix, iy = int(np.floor(x)), int(np.floor(y))
    nx, ny = int(np.floor(x + .5)), int(np.floor(y + .5))
    h, w = valid.shape
    if not (0 <= ix < w-1 and 0 <= iy < h-1):
        raise ValueError('Witness outside array')
    nearest = points[ny, nx] if valid[ny, nx] else None
    patch = points[iy:iy+2, ix:ix+2]
    supported = valid[iy:iy+2, ix:ix+2]
    bilinear = None
    if supported.all():
        fx, fy = x-ix, y-iy
        bilinear = (1-fy)*((1-fx)*patch[0, 0]+fx*patch[0, 1])+fy*((1-fx)*patch[1, 0]+fx*patch[1, 1])
    return (nx, ny), nearest, bilinear, patch, supported


def synth():
    root = ET.fromstring('''<Product><Array_3D_Image><offset>4</offset><axis_index_order>Last Index Fastest</axis_index_order><Element_Array><data_type>IEEE754MSBSingle</data_type></Element_Array><Axis_Array><axis_name>Band</axis_name><elements>3</elements><sequence_number>1</sequence_number></Axis_Array><Axis_Array><axis_name>Line</axis_name><elements>2</elements><sequence_number>2</sequence_number></Axis_Array><Axis_Array><axis_name>Sample</axis_name><elements>2</elements><sequence_number>3</sequence_number></Axis_Array><Special_Constants><missing_constant>0</missing_constant><invalid_constant>0</invalid_constant></Special_Constants></Array_3D_Image></Product>''')
    grid = np.array([[[0, 2, 3], [0, 0, 0]], [[4, 5, 6], [7, 8, 9]]])
    raw = b'ABCD' + grid.transpose(2, 0, 1).astype('>f4').tobytes()
    points, valid = decode(root, raw)
    assert np.array_equal(grid, points) and valid.tolist() == [[True, False], [True, True]]
    _, closest, interp, _, support = sample(points, valid, (.3, .3))
    assert np.array_equal(closest, grid[0, 0]) and interp is None and support.sum() == 3
    points[0, 1] = (1, 2, 3)
    valid[0, 1] = True
    _, _, interp, _, _ = sample(points, valid, (.5, .5))
    assert np.allclose(interp, points.mean(axis=(0, 1)))
    try:
        decode(root, raw[:-1])
    except ValueError:
        pass
    else:
        raise AssertionError('Truncated array accepted')
    print('PASS XYR BSQ endian, component-zero, missing support, bilinear, truncated array')
    class Pinhole:
        c = np.zeros(3)
        def project(self, vectors):
            return vectors[..., :2] / vectors[..., 2:3]
    y, x = np.indices((3,3))
    grid = np.stack([x*2,y*2,np.full_like(x,2)],axis=2).astype(float)
    valid = np.ones((3,3),bool)
    valid[1,1] = False
    grid[0,0,0] = 4 # deliberately inconsistent projection, >1 pixel
    stats, support, depths = audit_map(grid,valid,Pinhole(),np.array([0,0,1]))
    assert stats['projected_support_count'] == 7 and not support[0,0] and not support[1,1]
    assert stats['horizontal_edge_length_quantiles']['50'] == 2 and stats['vertical_edge_length_quantiles']['50'] == 2
    assert np.isnan(depths[0,0]) and np.isnan(depths[1,1])
    print('PASS XYR fixed projection/neighbor footprint, missing and poisoned coordinate refusal')


def audit_map(points, valid, camera, forward):
    """Bound projected support and report raw-neighbor physical footprint distributions."""
    ys, xs = np.nonzero(valid)
    vectors = points[ys, xs] - camera.c
    depth = vectors @ forward
    coords = camera.project(vectors)
    residual = np.linalg.norm(coords - np.column_stack([xs, ys]), axis=1)
    good = np.isfinite(residual) & (depth > 0) & (residual <= 1)
    support = np.zeros(valid.shape, bool)
    support[ys[good], xs[good]] = True
    distances = np.full(valid.shape, np.nan)
    distances[ys[good], xs[good]] = depth[good]
    def quantiles(values):
        return {str(k):float(np.percentile(values,k)) for k in (0,5,50,95,100)} if len(values) else None
    horizontal = support[:,1:] & support[:,:-1]
    vertical = support[1:,:] & support[:-1,:]
    h_edges = np.linalg.norm(points[:,1:][horizontal]-points[:,:-1][horizontal],axis=1)
    v_edges = np.linalg.norm(points[1:,:][vertical]-points[:-1,:][vertical],axis=1)
    stats = {'projected_support_count':int(good.sum()),'reprojection_raw_px_quantiles':quantiles(residual[np.isfinite(residual)]),
             'forward_depth_quantiles':quantiles(depth[good]),'horizontal_edges':len(h_edges),'horizontal_edge_length_quantiles':quantiles(h_edges),
             'vertical_edges':len(v_edges),'vertical_edge_length_quantiles':quantiles(v_edges)}
    return stats, support, distances


def draw_board(camera, valid, support, distance, stats, out, scene_title="NASA Mastcam-Z Sol 4", depth_title="JPL forward depth (raw grid)"):
    from PIL import Image, ImageDraw, ImageFont
    # Depth is shown only where the independent map reprojects within 1 px.
    rgb = camera.rgb.copy()
    mask = (rgb.astype(np.float64)*.25).astype(np.uint8)
    mask[valid] = (mask[valid].astype(np.float64)*.4 + np.array([255,120,40])*.6).astype(np.uint8)
    mask[support] = (rgb[support].astype(np.float64)*.45 + np.array([25,220,150])*.55).astype(np.uint8)
    depths = np.zeros_like(rgb)
    if support.any():
        lo, hi = np.percentile(distance[support],[5,95]); hi=max(hi,lo+1e-9)
        t = (np.clip(distance[support],lo,hi)-lo)/(hi-lo)
        colors = np.column_stack([255*(1-t), 160+70*t, 50+205*t])
        depths[support] = colors.astype(np.uint8)
    else:
        lo=hi=float('nan')
    w,h=640,466
    board=Image.new('RGB',(w*3+48,h+128),(17,22,28))
    draw=ImageDraw.Draw(board)
    try:
        font=ImageFont.truetype('segoeui.ttf',24); small=ImageFont.truetype('segoeui.ttf',18)
    except OSError:
        font=ImageFont.load_default(); small=font
    titles=[scene_title,'JPL XYR: support, no fill',depth_title]
    for i, data in enumerate([rgb,mask,depths]):
        x=12+i*(w+12);draw.text((x,9),titles[i],font=font,fill='white')
        board.paste(Image.fromarray(data).resize((w,h),Image.Resampling.NEAREST),(x,43))
    draw.text((12,h+54),f'Green: valid and <=1 px reprojection ({stats["projected_support_count"]:,}); orange: valid outside projection gate; black: no supported depth.',font=small,fill=(210,225,229))
    draw.text((12,h+84),f'Depth color: 5th-95th percentile {lo:.2f} to {hi:.2f} XYZ units. No material/scene registration or independent physical ranging.',font=small,fill=(210,225,229))
    board.save(out/'reference-board.png')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--self-test', action='store_true')
    for name in ('left-label', 'left-browse', 'right-label', 'right-browse', 'xyr-label', 'xyr-image', 'witness', 'out'):
        parser.add_argument('--'+name, type=Path)
    args = parser.parse_args()
    synth()
    if args.self_test:
        return
    if not all((args.left_label, args.left_browse, args.right_label, args.right_browse, args.xyr_label, args.xyr_image, args.witness, args.out)):
        parser.error('Actual comparison requires all eight file paths')
    for key, path in [('label',args.xyr_label),('image',args.xyr_image),('witness',args.witness)]:
        if sha(path) != EXPECTED[key]:
            raise ValueError('Unbound source: '+key)
    if hashlib.md5(args.xyr_label.read_bytes()).hexdigest() != '3c8b12e80cab18752a7749bc0060e574' or hashlib.md5(args.xyr_image.read_bytes()).hexdigest() != '09be8a544a145ab76ee6956de3418899':
        raise ValueError('PDS registry MD5 mismatch')
    science = api['Camera'](args.left_label, args.left_browse)
    ops = api['Camera'](args.xyr_label, args.left_browse)
    prior = json.loads(args.witness.read_text())
    meta = prior['metadata']
    if [science.label_sha, science.image_sha] != [meta['label_sha'][0], meta['image_sha'][0]]:
        raise ValueError('Unbound science camera source')
    if science.utc != ops.utc or science.frame != ops.frame or any(not np.array_equal(getattr(science,n),getattr(ops,n)) for n in 'cahvor'):
        raise ValueError('Camera/frame mismatch')
    dp = fields(ops.root, 'Derived_Product_Parameters')[0]
    frame = [(value(e,'coordinate_space_frame_type'), [(value(i,'index_id'),value(i,'index_value_number')) for i in fields(e,'Coordinate_Space_Index')]) for e in fields(dp,'Coordinate_Space_Reference')]
    sources = [value(e,'lidvid_reference') for e in fields(ops.root,'Source_Product_Internal')]
    if frame != ops.frame or value(dp,'derived_image_type_name') != 'XYZ_FILTER_MAP' or value(ops.root,'geometry_projection_type') != 'Raw' or len(sources)!=2 or any('0667301401_000ecm_n0010052aut_04096_110085j' not in s for s in sources):
        raise ValueError('Unexpected XYZ geometry/source pair')
    points, valid = decode(ops.root,args.xyr_image.read_bytes())
    if points.shape != (1200,1648,3):
        raise ValueError('Unexpected raw pixel dimensions')
    right = api['Camera'](args.right_label, args.right_browse)
    if api['metadata'](science, right) != meta:
        # JSON normalizes tuples to arrays, so compare the serialized structure.
        if json.loads(json.dumps(api['metadata'](science, right))) != meta:
            raise ValueError('Witness camera provenance mismatch')
    ex = api['norm'](right.c - science.c)
    ez = api['norm'](science.a + right.a - ((science.a + right.a) @ ex) * ex)
    results = []
    for row in prior['matches']:
        xy = np.asarray(row['raw_left'])
        estimate = np.asarray(row['point_rover_nav_m'])
        nearest_xy, nearest, bilinear, patch, support = sample(points,valid,xy)
        def compare(point, pixel):
            if point is None:
                return {'status':'NOT_MEASURED_MISSING'}
            if (point-science.c) @ ez <= 0:
                return {'status':'NOT_MEASURED_BEHIND_CAMERA'}
            reprojection = float(np.linalg.norm(science.project(point-science.c)-pixel))
            if reprojection > 1:
                return {'status':'NOT_MEASURED_REPROJECTION','reprojection_raw_px':reprojection,'point':point.tolist()}
            depth = float((point-science.c) @ ez)
            lo, hi = row['quantization_range_m']
            return {'status':'OBSERVED', 'point':point.tolist(), 'reprojection_raw_px':reprojection,
                    'xyr_forward_depth':depth, 'depth_residual':depth-row['depth_m'],
                    'xyz_residual':float(np.linalg.norm(point-estimate)), 'within_quantization_interval':bool(lo<=depth<=hi)}
        patch_depths = (patch[support]-science.c) @ ez
        results.append({'left_raw':xy.tolist(),'rectified_left':row['left'],'estimate_forward_m':row['depth_m'],
                        'nearest_xy':nearest_xy, 'nearest_pixel_offset':float(np.linalg.norm(np.asarray(nearest_xy)-xy)),
                        'nearest':compare(nearest,nearest_xy),'bilinear':compare(bilinear,xy),
                        'support_count':int(support.sum()),'support_depth_range': [float(patch_depths.min()),float(patch_depths.max())] if len(patch_depths) else None})
    survey, support, distances = audit_map(points,valid,science,ez)
    report = {'map_survey':survey,'status':'OBSERVED_REFERENCE_COMPARISON' if any(r['nearest']['status']=='OBSERVED' for r in results) else 'NOT_MEASURED_NO_DIRECT_REFERENCE',
              'source_hashes':EXPECTED,'valid_xyr_pixels':int(valid.sum()),'total_xyr_pixels':int(valid.size),
              'exact_camera_model_match':True,'source_lids':sources,'frame':frame,'results':results,
              'limit':'Independent JPL operational processing of same exposures, not independent physical ground truth; generic label unit DN; verify XYZ coordinate convention in SIS; world registration remains unmeasured.'}
    if args.out.exists():
        raise ValueError('output exists')
    args.out.mkdir(parents=True)
    (args.out/'receipt.json').write_text(json.dumps(report,indent=2))
    draw_board(science,valid,support,distances,survey,args.out)
    print(json.dumps(report,indent=2))

if __name__ == '__main__':
    main()
