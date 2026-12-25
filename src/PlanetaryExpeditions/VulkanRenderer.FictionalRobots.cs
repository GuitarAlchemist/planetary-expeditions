using System.Numerics;
using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private sealed record FictionalRobotBuffer(VkBuffer Buffer,VkDeviceMemory Memory,nint Address);
    private readonly FictionalRobotBuffer?[] fictionalRobotBuffers=new FictionalRobotBuffer?[FramesInFlight];
    private readonly FictionalRobotBuffer?[] fictionalSurfaceBuffers=new FictionalRobotBuffer?[FramesInFlight];
    private readonly Vertex[]?[] fictionalRobotUploaded=new Vertex[]?[FramesInFlight];
    private Vertex[] fictionalRobotVertices=[];
    private Vector3[] fictionalSurfaceCoordinates=[];
    private FictionalRobots.Breed fictionalDogBreed;
    private VkPipeline? fictionalMaterialPipeline;
    private GpuMesh? fictionalRobotNotice;
    private (int Width,int Height) fictionalNoticeSize;
    private const int NoticeMaxVertices=32768;

    internal void SetFictionalRobots(FictionalRobots.Frame sample)
    {
        if(sample.Vertices.Length>FictionalRobots.VertexCapacity)throw new InvalidOperationException("Fictional robot geometry exceeds fixed budget.");
        if(sample.SurfaceCoordinates.Length!=sample.Vertices.Length)throw new InvalidOperationException("Fictional surface coordinate count mismatch.");
        if(fictionalDogBreed!=sample.DogBreed){fictionalNoticeSize=default;fictionalDogBreed=sample.DogBreed;}
        fictionalRobotVertices=sample.Vertices;
        fictionalSurfaceCoordinates=sample.SurfaceCoordinates;
    }

    // Scene color and shadow read the same snapshot. Only write a mapped slot after its fence.
    private void PrepareFictionalRobots(int slot)
    {
        if(fictionalRobotVertices.Length==0||ReferenceEquals(fictionalRobotUploaded[slot],fictionalRobotVertices))return;
        if(fictionalMaterialPipeline is null)
        {
            var vertex=Shader(device,FictionalRobotMaterialShaders.Compile(ShaderSources.Folder,true));
            try
            {
                var fragment=Shader(device,FictionalRobotMaterialShaders.Compile(ShaderSources.Folder,false));
                try{fictionalMaterialPipeline=Pipeline(device,layout,renderPass,vertex,fragment,fictionalSurface:true);}
                finally{device.DestroyShaderModule(fragment,null);}
            }
            finally{device.DestroyShaderModule(vertex,null);}
        }
        var buffer=fictionalRobotBuffers[slot]??=CreateFictionalRobotBuffer(sizeof(Vertex));
        fictionalRobotVertices.AsSpan().CopyTo(new Span<Vertex>((Vertex*)buffer.Address,fictionalRobotVertices.Length));
        var surface=fictionalSurfaceBuffers[slot]??=CreateFictionalRobotBuffer(sizeof(Vector3));
        fictionalSurfaceCoordinates.AsSpan().CopyTo(new Span<Vector3>((Vector3*)surface.Address,fictionalSurfaceCoordinates.Length));
        fictionalRobotUploaded[slot]=fictionalRobotVertices;
    }

    private FictionalRobotBuffer CreateFictionalRobotBuffer(int stride)
    {
        var size=new ByteSize((nuint)(FictionalRobots.VertexCapacity*stride));
        var buffer=device.CreateBuffer(new VkBufferCreateInfo{Size=size,Usage=VkBufferUsageFlags.VertexBufferBit,SharingMode=VkSharingMode.Exclusive},null);
        VkDeviceMemory? memory=null;
        try
        {
            var allocation=AllocateForVertices(buffer);
            memory=allocation;device.BindBufferMemory(buffer,allocation,memoryOffset:ByteSize.Zero);
            var address=device.MapMemory<byte>(new MapInfo(allocation){Region=new MapRegion{Size=size}});
            return new(buffer,allocation,(nint)address);
        }
        catch
        {
            device.DestroyBuffer(buffer,null);
            if(memory is {} value)device.FreeMemory(value,null);
            throw;
        }
    }

    private void DrawFictionalRobots(CommandBuffer cb,bool sceneColor)
    {
        if(fictionalRobotVertices.Length==0)return;
        var buffer=fictionalRobotBuffers[frame%FramesInFlight]!;
        if(sceneColor&&!Wireframe)
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics,fictionalMaterialPipeline!.Value);
            cb.BindVertexBuffer(1,fictionalSurfaceBuffers[frame%FramesInFlight]!.Buffer);
        }
        cb.BindVertexBuffer(0,buffer.Buffer);
        cb.Draw(fictionalRobotVertices.Length,1,0,0);
        if(sceneColor&&!Wireframe)cb.BindPipeline(VkPipelineBindPoint.Graphics,moonDestination is null?pipeline:airlessPipeline);
    }

    // The label is a fixed-size screen notice only when this explicit mode is active.
    // Use genuine proportional text, never a silent NASA-lookalike exhibition.
    internal bool FictionalRobotNoticeReady=>fictionalRobotNotice is not null&&fictionalNoticeSize==Size;
    internal void UpdateFictionalRobotNotice()
    {
        if(fictionalRobotVertices.Length==0||RealText.Active is not {} font||fictionalNoticeSize==Size)return;
        var (width,height)=Size;
        if(width<320||height<180)return;
        var scale=Math.Min(width/1280f,height/720f);
        var px=Math.Clamp((int)MathF.Round(18*scale),12,54);
        var center=new Vector2(width*.5f,height-18*scale);
        var ink=new Vector3(.45f,.91f,1);var back=new Vector3(.07f,.10f,.12f);
        var text=font.IsFrench?"ROBOTS FICTIFS : QUADRUPÈDE / SERPENT":"FICTIONAL ROBOTS: QUADRUPED / SERPENT";
        var mesh=new List<Vertex>();
        if(font.Layout(text,px).Missing!=0)return;
        font.AddWheelWord(mesh,text,center,ink,back,px);
        if(mesh.Count>NoticeMaxVertices)return;
        var half=new Vector2(Math.Min(width*.45f,225*scale),15*scale);
        Vertex V(float x,float y)=>new(new(center.X+x,center.Y+y,0),Vector3.Zero,back);
        Geometry.AddQuad(mesh,V(-half.X,-half.Y),V(half.X,-half.Y),V(half.X,half.Y),V(-half.X,half.Y));
        device.WaitIdle(); // only on initial notice or window resize, never an animation frame upload
        Destroy(fictionalRobotNotice);fictionalRobotNotice=Upload([..mesh]);
        fictionalNoticeSize=Size;
    }
    private void DrawFictionalRobotNotice(CommandBuffer cb)
    {
        if(moonDestination is null&&exploreHud is null&&!LocationMapOpen&&fictionalRobotVertices.Length>0&&fictionalRobotNotice is {} label)
            Draw(cb,label);
    }

    private void DestroyFictionalRobots()
    {
        if(fictionalMaterialPipeline is {} material)device.DestroyPipeline(material,null);
        Destroy(fictionalRobotNotice);
        foreach(var buffer in fictionalRobotBuffers.Concat(fictionalSurfaceBuffers))
        {
            if(buffer is null)continue;
            device.UnmapMemory(buffer.Memory);
            device.DestroyBuffer(buffer.Buffer,null);
            device.FreeMemory(buffer.Memory,null);
        }
    }
}