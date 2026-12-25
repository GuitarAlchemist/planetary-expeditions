"""Portable spectral-tile controls; NASA data and Vulkan remain local witnesses."""
import runpy
import unittest
from pathlib import Path

import numpy as np

proto = runpy.run_path(str(Path(__file__).with_name("proto-sol3-spectrum-tile.py")))
spectrum = proto["spectrum"]
side = proto["SIDE"]


class SpectrumTileTests(unittest.TestCase):
    def test_seed_and_normalization(self):
        tile = spectrum(43, 3.0, 1.0, 1.0, 1.0)
        self.assertEqual(tile.shape, (side, side))
        self.assertTrue(np.isfinite(tile).all())
        self.assertAlmostEqual(float(tile.mean()), 0.0, places=12)
        self.assertAlmostEqual(float(tile.std()), 1.0, places=12)
        np.testing.assert_array_equal(tile, spectrum(43, 3.0, 1.0, 1.0, 1.0))
        self.assertFalse(np.array_equal(tile, spectrum(44, 3.0, 1.0, 1.0, 1.0)))

    def test_frequency_support_and_distinct_control(self):
        # Independent full DFT, rather than the generator's half-spectrum.
        frequencies = np.fft.fftfreq(side)
        radial = np.hypot(frequencies[:, None], frequencies[None, :])
        for single, lower, upper in [(False, 1 / 64, 0.5), (True, 1 / 12, 1 / 6)]:
            with self.subTest(single=single):
                tile = spectrum(43, 3.0, 1.0, 1.0, 1.0, single)
                power = abs(np.fft.fft2(tile)) ** 2
                outside = (radial < lower) | (radial > upper)
                self.assertLess(float(power[outside].sum() / power.sum()), 1e-20)
        broad = spectrum(43, 3.0, 1.0, 1.0, 1.0)
        control = spectrum(43, 3.0, 1.0, 1.0, 1.0, True)
        self.assertGreater(float(np.linalg.norm(broad - control)), 1.0)

    def test_physical_sampling(self):
        yy, xx = np.indices((side, side), dtype=float)
        height = 2 * xx - 3 * yy + 1
        x = np.array([10.25, 20.5])
        y = np.array([7.75, 12.25])
        np.testing.assert_allclose(proto["sample"](height, x, y), 2 * x - 3 * y + 1)
        with self.assertRaises(ValueError):
            proto["sample"](height, np.array([side - 1.0]), y[:1])

    def test_flat_plane_has_no_residual(self):
        region = {"scales": [
            {"pixels": n, "median": [1.0, 1.0, n - 1, n - 1]}
            for n in proto["SCALES"]
        ]}
        residuals = proto["measure"](np.zeros((side, side)), 1.0, 1.0, region)
        np.testing.assert_allclose(residuals, 0.0, atol=1e-12)


class MetricSlopePayloadTests(unittest.TestCase):
    def test_periodic_metric_slope_encoding(self):
        micro = runpy.run_path(str(Path(__file__).with_name("proto-jezero-microrelief.py")))
        count = sum(2*(512 >> level)**2*4 for level in range(10))
        original = np.arange(count, dtype=np.int64).astype(np.uint8).tobytes()
        # Height in metres; analytic periodic central difference along x.
        dx, dz, amplitude = .0003, .0004, .0001
        x = np.arange(256)
        height = np.tile(amplitude*np.sin(2*np.pi*x/32), (256,1))
        packed, rms, maximum = micro["bake"](original, height, dx, dz)
        first = np.frombuffer(packed, dtype=np.uint8, count=512*512*8).reshape(2,512,512,4)
        stock = np.frombuffer(original, dtype=np.uint8, count=512*512*8).reshape(first.shape)
        slope_x = amplitude*np.sin(2*np.pi/32)/dx * np.cos(2*np.pi*x/32)
        slope_x = np.tile(slope_x,(512,2))
        np.testing.assert_allclose((first[0,:,:,1].astype(float)-128)/127, slope_x, atol=.5/127+1e-12)
        self.assertTrue((first[0,:,:,2] == 128).all())
        np.testing.assert_array_equal(stock[1], first[1])
        np.testing.assert_array_equal(stock[0,:,:,0], first[0,:,:,0])
        np.testing.assert_array_equal(stock[0,:,:,3], first[0,:,:,3])
        self.assertAlmostEqual(maximum, amplitude*np.sin(2*np.pi/32)/dx)
        self.assertAlmostEqual(rms, maximum/np.sqrt(2))

    def test_refuse_unrepresentable_payload(self):
        micro = runpy.run_path(str(Path(__file__).with_name("proto-jezero-microrelief.py")))
        count = sum(2*(512 >> level)**2*4 for level in range(10))
        height = np.tile(np.sin(2*np.pi*np.arange(256)/32), (256,1))
        with self.assertRaises(ValueError):
            micro["bake"](bytes(count),height,.0003,.0004)
        with self.assertRaises(ValueError):
            micro["bake"](b"",np.zeros((256,256)),.0003,.0004)

if __name__ == "__main__":
    unittest.main(verbosity=2)
