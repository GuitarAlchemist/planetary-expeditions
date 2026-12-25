# Scenic virtual Ingenuity traversal

After the existing virtual takeoff completes, a local mailbox owner can ask for one continuous direction instead of repeatedly issuing two-second joystick pulses:

```powershell
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <fresh-live-box> -Action drone-traverse -HeadingDegrees 60 -DistanceM 500
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <fresh-live-box> -Action drone-view -View onboard
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <fresh-live-box> -Action drone-view -View chase
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <fresh-live-box> -Action status
```

Headings are clockwise from north in virtual Jezero world axes. The example 500m intent is **not** a reachable destination: the CPU planner checks actual native ground and clearance, existing launch-centred 35m radius and rover keep-out, and returns a segment of at most 25m. It refuses takeoff/landing, unsafe near-rover direction, missing or rising ground and any segment shorter than 2m. Requested distance is not a surveyed mountain coordinate. Local user input wins. The actual simulation retains native ground, collision and velocity bounds, uses the same existing continuous virtual sticks and does not connect to a real aircraft or device.

One finite route has at most 1800 fixed 120Hz ticks (15s). It records the real travelled distance and position, requested/planned distance, goal, planning reason, existing limit counters and remaining distance. An initial failed guard tick may recover once, only after the unmodified guard stopped horizontal movement; any later guard stops the route. On reaching the goal or timing out, a bounded 20s manual zero-stick hold prevents the existing survey circle from immediately returning. The existing velocity integrator decelerates, so the measured final position can differ from the planned goal by the stated tolerance. On hold expiry, existing virtual landing is requested; the user can explicitly land, move, start another route or gain immediate control. A refused/incomplete route is never proof of arrival.

Native CPU witness: after 3.5s of the existing takeoff, heading 60° requested500m → plan25m, actual25.150m in 1368 ticks (11.4s), remaining0.150m, unchanged original radius. After an additional five seconds of hold the displacement was only 0.1435m. Deterministic across two identical native simulations, 14 PASS. External CLI/mailbox CPU replay: requested15m, actual15.150m, terminal remaining0.195m, 864 ticks, two confirmed view switches during the route, no guard limits, then LANDING acknowledged. Existing camera, robot and pulse checks: 11+22+7 PASS. The default manual joystick/survey behaviors remain unchanged unless this explicit scenic route owns the hold. GPU/Cast not verified. The 25-stage Cast itinerary now alternates onboard/chase during one continuous route before waiting for actual displacement and landing. Checkpoint requests remain NOT_MEASURED.

```
WalkCameraCheck.exe --drone-traverse-check <native-terrain-json> <robot-assets>
```
