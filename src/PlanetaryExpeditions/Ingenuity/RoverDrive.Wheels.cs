using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// The wheels turn as far as they really go: what each wheel's middle covers in its own plane, divided by its radius. Up a
/// rock and down again too, since a wheel that does not slip turns around the point it touches. The corner wheels are steered
/// along their own path around the rover's turn, as on the real one, so that they do not scrape sideways either.
/// </summary>
internal sealed partial class RoverDrive
{
    private const float SteerRate = 2f * (float)TickSeconds; // radians a tick. Assumed: the real motors take far longer

    private float[] _rolls = new float[RoverSuspension.Wheels], _steers = new float[RoverSuspension.Wheels];

    /// <summary>The wheels of the displayed model. Without them, they are not turned.</summary>
    public RoverSuspension? Rolling { get; init; }

    /// <summary>Whether its corner wheels follow a turn. It needs <see cref="Suspension"/>, which then feels rocks with them as they stand.</summary>
    public bool Steering { get; init; }

    /// <summary>How far each wheel has turned on its axle, forward, from -pi to pi. Null if they are not turned.</summary>
    public IReadOnlyList<float>? Rolls => Rolling is null || Motion is null ? null : _rolls;

    /// <summary>How far each wheel is steered to the left, in radians. The middle ones never are.</summary>
    public IReadOnlyList<float> Steers => _steers;

    /// <summary>What moves each corner wheel with the neck that holds it. Null while all are straight.</summary>
    public Matrix4x4[]? Necks { get; private set; }

    // How each wheel goes along with such a move, over flat ground: to the left and ahead.
    private Vector2[]? Way(Vector2 to, float heading)
    {
        if ((Rolling ?? Suspension) is not { } model) return null;
        var middle = Heading + (MathF.IEEERemainder(heading - Heading, MathF.Tau) / 2);
        Vector2 left = Left(middle), ahead = Ahead(middle), gone = to - new Vector2(Position.X, Position.Z);
        return [.. model.Middles.Select(m =>
        {
            var d = gone + ((Left(heading) - Left(Heading)) * m.X) + ((Ahead(heading) - Ahead(Heading)) * m.Z);
            return new Vector2(Vector2.Dot(d, left), Vector2.Dot(d, ahead));
        })];

        static Vector2 Ahead(float h) => new(-MathF.Sin(h), MathF.Cos(h));
        static Vector2 Left(float h) => new(MathF.Cos(h), MathF.Sin(h));
    }

    // Where the corner wheels point next: along their way, forward or backwards, whichever is nearer to straight.
    private float[] Steered(Vector2 to, float heading, float most)
    {
        if (!Steering || Way(to, heading) is not { } way) return _steers;
        return [.. way.Select((d, i) =>
        {
            if (RoverSuspension.Neck(i) < 0 || d.Length() < 1e-5f) return _steers[i];
            var along = d.Y < 0 ? MathF.Atan2(-d.X, -d.Y) : MathF.Atan2(d.X, d.Y);
            if (MathF.Abs(along) < 1e-4f) along = 0; // straight, so that nothing is left of a turn
            return _steers[i] + Math.Clamp(along - _steers[i], -most, most);
        })];
    }

    private void Roll(Matrix4x4 pose, RoverSuspension.Shape? shape, float[] steers, Vector2[]? way)
    {
        if (Rolling is not { } wheels) return;
        for (var i = 0; i < _rolls.Length; i++)
        {
            var middle = Vector3.Transform(shape?.Middles[i] ?? wheels.Middles[i], pose);
            var d = middle - Vector3.Transform(_shape?.Middles[i] ?? wheels.Middles[i], _pose);
            var axle = Vector3.TransformNormal(shape?.AxleOf(i) ?? Vector3.UnitX, pose);
            d -= axle * Vector3.Dot(d, axle);
            float side;
            if (way is not null) side = Vector2.Dot(way[i], new(MathF.Sin(steers[i]), MathF.Cos(steers[i])));
            else if (Suspension!.By(shape ?? Suspension.Solve(_lifts), i, pose, _rocks!, _leaving) is { } rock) side = Vector3.Dot(Vector3.Cross(middle - rock.Place, d), axle); // down the side it is on
            else continue;
            _rolls[i] = MathF.IEEERemainder(_rolls[i] + (MathF.Sign(side) * d.Length() / wheels.Radii[i]), MathF.Tau);
        }
    }
}
