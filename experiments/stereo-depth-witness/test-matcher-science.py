"""Portable synthetic gate: no NASA files, no renderer, no network."""
from pathlib import Path
import runpy

root = Path(__file__).parent
matcher = runpy.run_path(str(root / 'compare-matcher.py'))
science = runpy.run_path(str(root / 'science-rad-diagnostic.py'))
rows = matcher['synthetic']()
baseline = [row for row in rows if row['descriptor'] == 'ncc']
assert len(baseline) == 6, 'Missing NCC control'
for row in baseline:
    assert row['correct'], row
    print('PASS stereo NCC:', row['case'])
alternate = [row for row in rows if row['descriptor'] == 'census']
assert len(alternate) == 6, 'Missing alternate descriptor control'
print('Census diagnostic (not a promotion gate):', sum(row['correct'] for row in alternate), '/', len(alternate))
controls = science['synthetic']()
assert len(controls) == 5, 'Missing science control'
for row in controls:
    assert row['pass_'], row
    print('PASS stereo RAD:', row['case'])
