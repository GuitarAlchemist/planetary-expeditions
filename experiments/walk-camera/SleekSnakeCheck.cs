using System.Numerics;
using PlanetaryExpeditions;

internal static class SleekSnakeCheck
{
    internal static void Run(Action<string,bool,string> check,string terrain)
    {
        var stage=TerrainTile.Load(terrain).GroundLevelStage();var ground=stage.Ground!;
        var rover=new Vector3(-2.2f,.029786272f,3.4f);var heli=new Vector3(1.7f,0,3.4f);
        var anchor=new Vector2(rover.X,rover.Z);
        var fast=FictionalRobots.SnakeGait.Fast;var sleek=FictionalRobots.SnakeStyle.Sleek;var classic=FictionalRobots.SnakeStyle.Classic;
        var chosen=new FictionalRobots(anchor,snakeGait:fast,snakeStyle:sleek);
        var repeat=new FictionalRobots(anchor,snakeGait:fast,snakeStyle:sleek);
        var baseline=new FictionalRobots(anchor,snakeGait:fast,snakeStyle:classic);
        var part=FictionalRobots.SleekSnakePartSizes;int links=FictionalRobots.SnakeDimensions(fast).Links;
        int size=part["snake_sleek_link"],jointSize=part["snake_sleek_joint"],headSize=part["snake_sleek_head"];
        bool invalid=false;try{FictionalRobots.ReadSnakeStyle("other");}catch(InvalidDataException){invalid=true;}
        check("sleek is explicit, classic default, invalid style rejected",FictionalRobots.ReadSnakeStyle(null)==classic&&FictionalRobots.ReadSnakeStyle("sleek")==sleek&&invalid,"snake visual style independent from speed and dog gait");
        bool same=true,deterministic=true,known=true,finite=true,wound=true,budget=true;
        float low=float.PositiveInfinity,high=float.NegativeInfinity,adjacentGap=float.PositiveInfinity,nonNeighborGap=float.PositiveInfinity,headGap=float.PositiveInfinity;
        float firstWidth=0,lastWidth=0;int supported=0,maxVerts=0;
        for(int tick=0;tick<600;tick++)
        {
            chosen.Advance(1f/60);repeat.Advance(1f/60);baseline.Advance(1f/60);
            var a=chosen.Sample(ground,rover,heli);var b=baseline.Sample(ground,rover,heli);
            // Exact dog prefix and unmodified snake movement, including the fast 18-link sample.
            if(a.Dog is null||a.Snake is not {} snake||b.Snake is not {} baseSnake||b.Dog is null)continue;
            supported++;var nodes=snake.Nodes;
            same &= nodes.SequenceEqual(baseSnake.Nodes)&&a.DogVertices==b.DogVertices&&a.Vertices.AsSpan(0,a.DogVertices).SequenceEqual(b.Vertices.AsSpan(0,b.DogVertices))&&a.SurfaceCoordinates.AsSpan(0,a.DogVertices).SequenceEqual(b.SurfaceCoordinates.AsSpan(0,b.DogVertices));
            budget &= nodes.Length==links+1&&a.Vertices.Length==a.DogVertices+links*size+(links-1)*jointSize+headSize&&a.Vertices.Length<=FictionalRobots.VertexCapacity;
            maxVerts=Math.Max(maxVerts,a.Vertices.Length);
            if(tick%10==0)
            {
                var replay=repeat.Sample(ground,rover,heli);
                deterministic &= a.Vertices.SequenceEqual(replay.Vertices)&&a.SurfaceCoordinates.SequenceEqual(replay.SurfaceCoordinates);
                for(int i=a.DogVertices;i<a.Vertices.Length;i+=3)
                {
                    var p=a.Vertices[i];var q=a.Vertices[i+1];var r=a.Vertices[i+2];
                    finite &= float.IsFinite(p.Position.LengthSquared())&&float.IsFinite(q.Position.LengthSquared())&&float.IsFinite(r.Position.LengthSquared())&&Math.Abs(p.Normal.LengthSquared()-1)<2e-4f&&Math.Abs(q.Normal.LengthSquared()-1)<2e-4f&&Math.Abs(r.Normal.LengthSquared()-1)<2e-4f;
                    wound &= Vector3.Dot(Vector3.Cross(q.Position-p.Position,r.Position-p.Position),p.Normal+q.Normal+r.Normal)>0&&p.Color==q.Color&&q.Color==r.Color;
                }
            }
            var centres=new Vector3[links];var radii=new float[links];
            for(int i=0;i<links;i++)
            {
                var verts=a.Vertices.AsSpan(a.DogVertices+i*size,size);
                var center=(nodes[i]+nodes[i+1])/2;centres[i]=center;
                float pod=float.PositiveInfinity;
                var lateral=Vector3.Normalize(Vector3.Cross(Vector3.UnitY,nodes[i+1]-nodes[i]));
                float widthMin=float.PositiveInfinity,widthMax=float.NegativeInfinity;
                foreach(var v in verts)
                {
                    var p=v.Position;var floor=ground(p.X,-p.Z);
                    if(floor is not {} h||!float.IsFinite(h)){known=false;continue;}
                    pod=Math.Min(pod,p.Y-h);radii[i]=Math.Max(radii[i],Vector3.Distance(p,center));
                    var along=Vector3.Dot(p-center,lateral);widthMin=Math.Min(widthMin,along);widthMax=Math.Max(widthMax,along);
                }
                low=Math.Min(low,pod);high=Math.Max(high,pod);
                if(tick==0){if(i==0)firstWidth=widthMax-widthMin;else if(i==links-1)lastWidth=widthMax-widthMin;}
            }
            for(int i=0;i<links;i++)for(int j=i+2;j<links;j++)nonNeighborGap=Math.Min(nonNeighborGap,Vector3.Distance(centres[i],centres[j])-radii[i]-radii[j]);
            // Independent separating-plane oracle for every adjacent rigid module and its pin.
            for(int i=1;i<links;i++)
            {
                var joint=nodes[i];var axis=Vector3.Normalize(Vector3.Normalize(nodes[i]-nodes[i-1])+Vector3.Normalize(nodes[i+1]-nodes[i]));
                float PrevMax=float.NegativeInfinity,NextMin=float.PositiveInfinity,PinMin=float.PositiveInfinity,PinMax=float.NegativeInfinity;
                foreach(var v in a.Vertices.AsSpan(a.DogVertices+(i-1)*size,size))PrevMax=Math.Max(PrevMax,Vector3.Dot(v.Position-joint,axis));
                foreach(var v in a.Vertices.AsSpan(a.DogVertices+i*size,size))NextMin=Math.Min(NextMin,Vector3.Dot(v.Position-joint,axis));
                foreach(var v in a.Vertices.AsSpan(a.DogVertices+links*size+(i-1)*jointSize,jointSize))
                {var projection=Vector3.Dot(v.Position-joint,axis);PinMin=Math.Min(PinMin,projection);PinMax=Math.Max(PinMax,projection);}
                adjacentGap=Math.Min(adjacentGap,Math.Min(PinMin-PrevMax,NextMin-PinMax));
            }
            var headAxis=Vector3.Normalize(nodes[0]-nodes[1]);float backHead=float.PositiveInfinity,frontFirst=float.NegativeInfinity;
            foreach(var v in a.Vertices.AsSpan(a.Vertices.Length-headSize,headSize))backHead=Math.Min(backHead,Vector3.Dot(v.Position-nodes[0],headAxis));
            foreach(var v in a.Vertices.AsSpan(a.DogVertices,size))frontFirst=Math.Max(frontFirst,Vector3.Dot(v.Position-nodes[0],headAxis));
            headGap=Math.Min(headGap,backHead-frontFirst);
        }
        check("sleek 18-link morphology deterministic, dog and gait byte-identical",supported==600&&same&&deterministic&&budget&&finite&&wound,$"{supported}/600 native poses; max {maxVerts}/{FictionalRobots.VertexCapacity} vertices");
        check("sleek tail narrows substantially without changing contact plane",firstWidth<.16f&&lastWidth<firstWidth*.5f&&known&&low>-.015f&&high<.015f,$"front width {firstWidth:F3}m, tail {lastWidth:F3}m; actual native skid clearance {low:F4}..{high:F4}m");
        check("sleek adjacent shells/pins/head have separating planes and nonneighbours disjoint spheres",adjacentGap>.001f&&headGap>.005f&&nonNeighborGap>.05f,$"minimum adjacent/pin {adjacentGap:F4}m; head {headGap:F4}m; nonneighbor conservative sphere gap {nonNeighborGap:F4}m");
        var prior=Environment.GetEnvironmentVariable(FictionalRobots.SnakeStyleVariable);
        try
        {
            Environment.SetEnvironmentVariable(FictionalRobots.SnakeStyleVariable,"sleek");
            int frames=0;bool frameValid=true;
            var envelope=FictionalRobotVideo.ShadowEnvelope(stage,rover,heli,FictionalRobotVideo.Subject.Serpent,snakeGait:fast);
            foreach(var shot in FictionalRobotVideo.Sequence(stage,rover,heli,FictionalRobotVideo.Subject.Serpent,snakeGait:fast))
            {
                frameValid &= shot.Tick==frames*4&&shot.Count==links*size+(links-1)*jointSize+headSize;
                frames++;
            }
            var still=FictionalRobotCapture.Plan(stage,rover,heli,snakeGait:fast);
            frameValid &= still.Where(s=>s.Name.StartsWith("fictional-serpent")).All(s=>s.Pose.Vertices.Skip(s.Pose.DogVertices).All(v=>FictionalRobotCapture.Fits(s.View,v.Position)));
            check("sleek fast serpent still and 120-frame video preflight",frames==120&&frameValid&&envelope.Radius<stage.ShadowRadius*.5f,$"{frames} tracked 15fps poses; directional shadow radius {envelope.Radius:F2}m");
        }
        finally{Environment.SetEnvironmentVariable(FictionalRobots.SnakeStyleVariable,prior);}
    }
}
