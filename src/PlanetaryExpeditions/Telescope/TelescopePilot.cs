using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>A virtual, stationary optical view: only aim and focal power are changed.</summary>
internal sealed class TelescopePilot
{
    public const float MinimumPower = 6, InitialPower = 12, MaximumPower = 1000;
    private const double PowerStep = 1.25, ZoomResponse = 12, PanRadiansPerPixel = .003;
    private const double MaximumPitch = 89 * Math.PI / 180;
    private Vector3 _stationEye;
    private Vector3 _walkingEye;
    private Vector3 _walkingTarget;
    private float _wideFov;
    private double _yaw, _elevation, _effectivePower = 1;

    public bool Active { get; private set; }
    public float Power { get; private set; } = InitialPower;
    public float EffectivePower => (float)_effectivePower;
    internal Vector3? StationEye=>Active?_stationEye:null;
    internal float? OpticalField=>Active?FieldAtPower(_wideFov,EffectivePower):null;
    internal bool TrySetPower(float power)
    {
        if(!Active||!float.IsFinite(power)||power is <MinimumPower or >MaximumPower)return false;
        Power=power;return true;
    }

    /// <summary>Direction independent of the eye's origin; keeps fine aim away from (0,0,0).</summary>
    public Vector3 OpticalDirection
    {
        get
        {
            var (sin, cos) = Math.SinCos(_yaw);
            var (rise, across) = Math.SinCos(_elevation);
            return new((float)(sin * across), (float)rise, (float)(-cos * across));
        }
    }

    public readonly record struct View(Vector3 Eye, Vector3 Target, float VerticalFov);

    public bool Open(Vector3 eye, Vector3 target, float fov, Func<float, float, float?>? ground)
    {
        if (Active || ground is null || !float.IsFinite(fov) || fov <= 0 || fov >= MathF.PI
            || ground(eye.X, -eye.Z) is not { } g || !float.IsFinite(g))
            return false;
        var delta = target - eye;
        if (!TrySetDirection(delta)) return false;
        _walkingEye = eye;
        _walkingTarget = target;
        _stationEye = eye with { Y = MathF.Max(eye.Y, g + 1f) };
        _wideFov = fov;
        _effectivePower = 1;
        Active = true;
        return true;
    }

    private bool TrySetDirection(Vector3 direction)
    {
        var length = direction.LengthSquared();
        if (!float.IsFinite(length) || length <= 1e-8f) return false;
        var unit = Vector3.Normalize(direction);
        _yaw = Math.Atan2(unit.X, -unit.Z);
        _elevation = Math.Clamp(Math.Asin(Math.Clamp(unit.Y, -1, 1)), -MaximumPitch, MaximumPitch);
        return true;
    }

    /// <summary>Points to a direction already known in the virtual scene, for instance a lunar observation fixture.</summary>
    public bool TryPointAt(Vector3 worldDirection) => Active && TrySetDirection(worldDirection);

    public View Close()
    {
        Active = false;
        _effectivePower = 1;
        return new(_walkingEye, _walkingTarget, _wideFov);
    }

    // True angular projection: 1000x scales the tangent of half the field angle by 1/1000.
    public static float FieldAtPower(float wideFov, float power) =>
        (float)(2 * Math.Atan(Math.Tan(wideFov * .5) / power));

    public void AdjustPower(float steps)
    {
        if (Active && float.IsFinite(steps))
            Power = (float)Math.Clamp(Power * Math.Pow(PowerStep, Math.Clamp(steps, -64, 64)), MinimumPower, MaximumPower);
    }

    public void Aim(float horizontalPixels, float verticalPixels)
    {
        if (!Active || !float.IsFinite(horizontalPixels) || !float.IsFinite(verticalPixels)) return;
        // Keep slowing down all the way to 1000x; a fixed sensitivity floor makes the target jump at high power.
        var sensitivity = PanRadiansPerPixel * Math.Min(1.5 / _effectivePower, 1);
        _yaw = Math.IEEERemainder(_yaw + horizontalPixels * sensitivity, Math.Tau);
        _elevation = Math.Clamp(_elevation + verticalPixels * sensitivity, -MaximumPitch, MaximumPitch);
    }

    public View Update(float seconds)
    {
        if (!Active) return new(_walkingEye, _walkingTarget, _wideFov);
        var dt = float.IsFinite(seconds) ? Math.Clamp(seconds, 0, .25f) : 0;
        var blend = 1 - Math.Exp(-dt * ZoomResponse);
        var log = Math.Log(_effectivePower);
        _effectivePower = Math.Exp(log + (Math.Log(Power) - log) * blend);
        if (Math.Abs(Math.Log(_effectivePower / Power)) < .002) _effectivePower = Power;
        return new(_stationEye, _stationEye + OpticalDirection, FieldAtPower(_wideFov, (float)_effectivePower));
    }
}