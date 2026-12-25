# Optional virtual Ingenuity camera easing

Set `PLANETARY_DRONE_CAMERA_EASE=1` for the existing interactive drone scene. The default and the offline film/replay camera remain unchanged. V or mailbox `drone-view` switches between the existing rigs over a 1.25 second craft-relative arc, rather than crossing through the centre. Eye speed is bounded at 9 m/s and viewing angular speed at 110°/s; FOV eases 49°↔57°. Ground support is checked, and unsupported transition samples hold the last supported eye. This is a presentation aid, not an aircraft attitude estimate or a certified mesh-collision path.

The display direction damps changes when the actual existing simulation switches from a manual pulse to automatic survey. The physical position, yaw, collision, rotor time, inputs, and mode transitions stay unchanged. Real Jezero CPU witness: 1800 identical flight ticks, 60 Hz camera maximum 1.8333°/frame and 0.1500m/frame. Common static sample times at 30/60/120Hz differ by at most 6.711mm in eye position due to sampled speed limiting; aim and FOV differ by less than 0.00001°. Deterministic for the same fixed sample clock. No GPU/TV proof yet.

```
WalkCameraCheck.exe --flight-camera-ease <native-terrain-json> <robot-assets>
```
