using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Hidden cockpit ascent only. Search a finite grid within the existing native 1m local Jezero tile;
/// reject missing contact or steep/dominantly descending trajectories. Never fills a missing native ground sample.</summary>
internal sealed record MonocycleHillFilm(MonocycleRoute.Pose Start,float StartGround,float EndGround,float MaxGrade,float UphillFraction,int CandidatesChecked)
{
    public const string Mode="hill-cockpit";
    public const int FrameCount=150,FramesPerSecond=15,TicksPerFrame=4,FinalTick=(FrameCount-1)*TicksPerFrame,ThrottleTicks=480;
    public const float TargetDistance=48,MinimumGain=2,MaxGradeLimit=.16f;
    private const int SearchExtent=208,SearchStep=8,DirectionCount=16,MaxPreflights=128;
    public float Gain=>EndGround-StartGround;
    private readonly record struct Candidate(Vector2 Start,float Yaw,float Gain,float Down);

    internal void Advance(MonocyclePilot pilot,int start,int count)
    {
        if(!pilot.HillClimb||!pilot.Cockpit||start<0||count<0||start+count>FinalTick)throw new InvalidDataException("Hill capture requires isolated hill cockpit and bounded 60 Hz ticks.");
        for(int i=start;i<start+count;i++)
        {
            pilot.Step(i<ThrottleTicks?1:0,0);
            if(pilot.Blocked||pilot.Airborne||pilot.GroundGrade is not {} grade||MathF.Abs(grade)>MaxGradeLimit)
                throw new InvalidDataException($"Hill film native contact/grade refused at tick {i+1}.");
        }
    }

    internal static MonocycleHillFilm Select(Func<float,float,float?> ground,Vector3? rover=null,Vector3? heli=null)
    {
        // Ground coordinates measured relative to the existing landing anchor. Search only its known central area.
        // Rank coarse samples; then prove the actual pilot traverses the entire chosen line. No route resets.
        var ranked=new List<Candidate>();float best=0;
        for(int east=-SearchExtent;east<=SearchExtent;east+=SearchStep)
        for(int north=-SearchExtent;north<=SearchExtent;north+=SearchStep)
        {
            if(ground(east,north) is not {} first||!float.IsFinite(first))continue;
            var start=new Vector2(east,-north);
            for(int heading=0;heading<DirectionCount;heading++)
            {
                float yaw=heading*MathF.Tau/DirectionCount;
                var(sin,cos)=MathF.SinCos(yaw);var forward=new Vector2(sin,cos);
                float previous=first,down=0;bool valid=true;
                for(int step=1;step<=16;step++)
                {
                    var p=start+forward*(TargetDistance*step/16);
                    if(ground(p.X,-p.Y) is not {} h||!float.IsFinite(h)||MathF.Abs(h-previous)>MaxGradeLimit*3)
                    {valid=false;break;}
                    down+=MathF.Max(0,previous-h);previous=h;
                }
                if(!valid||down>.66f)continue;
                float gain=previous-first;best=MathF.Max(best,gain);
                if(gain>=MinimumGain)ranked.Add(new(start,yaw,gain,down));
            }
        }
        int attempts=0;
        foreach(var candidate in ranked.OrderByDescending(x=>x.Gain).ThenBy(x=>x.Down).Take(MaxPreflights))
        {
            attempts++;
            if(MonocyclePilot.HillStart(candidate.Start,candidate.Yaw,ground,rover,heli) is not {} pose)continue;
            var pilot=new MonocyclePilot(pose,ground,rover,heli,true,true);pilot.Enter();
            // Advance each actual tick even during the stationary hold at the end.
            float first=ground(pose.Centre.X,-pose.Centre.Z)!.Value,previous=first,down=0,maxGrade=0;
            int moving=0,uphill=0;bool valid=true;
            for(int tick=0;tick<FinalTick;tick++)
            {
                pilot.Step(tick<ThrottleTicks?1:0,0);
                var at=pilot.Pose.Centre;
                if(pilot.Blocked||pilot.Airborne||pilot.GroundGrade is not {} grade||MathF.Abs(grade)>MaxGradeLimit||
                    ground(at.X,-at.Z) is not {} h||!float.IsFinite(h)) {valid=false;break;}
                maxGrade=MathF.Max(maxGrade,MathF.Abs(grade));
                if(pilot.Speed>.05f){moving++;if(grade>.012f)uphill++;}
                down+=MathF.Max(0,previous-h);previous=h;
            }
            float fraction=moving>0?(float)uphill/moving:0;
            if(valid&&pilot.Speed==0&&!pilot.Airborne&&previous-first>=MinimumGain&&down<=.9f&&fraction>=.7f&&pilot.Pose.Distance is >40 and <60)
                return new(pose,first,previous,maxGrade,fraction,attempts);
        }
        throw new InvalidDataException(FormattableString.Invariant($"No supported native uphill film (needs {MinimumGain:F1}m rise over {TargetDistance:F0}m; best coarse candidate {best:F2}m, {attempts} exact profiles checked). No synthetic fallback."));
    }
}