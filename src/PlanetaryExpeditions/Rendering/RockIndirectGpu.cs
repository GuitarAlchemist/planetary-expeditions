using System.Numerics;
using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

/// <summary>One optional compute-to-indirect graphics path over the existing rock LOD vertex buffer.</summary>
internal sealed unsafe class RockIndirectGpu : IDisposable
{
    private readonly Device device;
    private readonly PhysicalDevice physical;
    private readonly Stack<Action> cleanup=[];
    private readonly VkPipelineLayout layout;
    private readonly VkPipeline pipeline;
    private readonly Frame[] slots;
    private readonly bool verify;
    public int Capacity {get;}
    private long verifiedFrames,verifiedCommands;
    private sealed record Buffer(VkBuffer Handle,VkDeviceMemory Memory,nint Mapped,ulong Bytes);
    private sealed class Frame(Buffer input,Buffer output,VkDescriptorSet set,int capacity,bool verify)
    {
        public readonly Buffer Input=input,Output=output;
        public readonly VkDescriptorSet Set=set;
        public readonly RockIndirectPlan.Command[]? Expected=verify?new RockIndirectPlan.Command[capacity]:null;
        public RockIndirectPlan.Push Push;
        public int Count,Pending;
    }

    public RockIndirectGpu(Device device,PhysicalDevice physical,int frames,int capacity,bool verify)
    {
        this.device=device;this.physical=physical;Capacity=capacity;this.verify=verify;
        try
        {
            var shader=ShaderSources.Compile(Path.Combine(ShaderSources.Folder,"rock-indirect.comp"),ShaderKind.ComputeShader);
            var setLayout=device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo{Bindings=
            [new VkDescriptorSetLayoutBinding{Binding=0,DescriptorType=VkDescriptorType.StorageBuffer,DescriptorCount=1,StageFlags=VkShaderStageFlags.ComputeBit},
             new VkDescriptorSetLayoutBinding{Binding=1,DescriptorType=VkDescriptorType.StorageBuffer,DescriptorCount=1,StageFlags=VkShaderStageFlags.ComputeBit}]},null);
            cleanup.Push(setLayout.Dispose);
            var pool=device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo{MaxSets=frames,PoolSizes=[new VkDescriptorPoolSize{Type=VkDescriptorType.StorageBuffer,DescriptorCount=frames*2}]},null);
            cleanup.Push(pool.Dispose);
            layout=device.CreatePipelineLayout([setLayout],[new VkPushConstantRange{StageFlags=VkShaderStageFlags.ComputeBit,Size=ByteSize.Of<RockIndirectPlan.Push>()}],null);
            cleanup.Push(()=>device.DestroyPipelineLayout(layout,null));
            VkShaderModule module;fixed(byte* code=shader)module=device.CreateShaderModule(new VkShaderModuleCreateInfo{CodeSize=new ByteSize((nuint)shader.Length),Code=(int*)code},null);
            try
            {
                fixed(byte* main="main\0"u8)pipeline=device.CreateComputePipeline(default,new VkComputePipelineCreateInfo{Stage=new VkPipelineShaderStageCreateInfo{Stage=VkShaderStageFlags.ComputeBit,Module=module,Name=main},Layout=layout},null);
            }
            finally{device.DestroyShaderModule(module,null);}
            cleanup.Push(()=>device.DestroyPipeline(pipeline,null));
            slots=new Frame[frames];
            for(int i=0;i<slots.Length;i++)
            {
                var input=Allocate((ulong)capacity*(ulong)sizeof(RockIndirectPlan.Entry),VkBufferUsageFlags.StorageBufferBit,true);
                var output=Allocate((ulong)capacity*(ulong)sizeof(RockIndirectPlan.Command),VkBufferUsageFlags.StorageBufferBit|VkBufferUsageFlags.IndirectBufferBit,verify);
                var set=device.AllocateDescriptorSet(pool,setLayout);
                var bi=new VkDescriptorBufferInfo{Buffer=input.Handle,Range=new ByteSize64(input.Bytes)};
                var oi=new VkDescriptorBufferInfo{Buffer=output.Handle,Range=new ByteSize64(output.Bytes)};
                device.UpdateDescriptorSets([
                    new VkWriteDescriptorSet{DstSet=set,DstBinding=0,DescriptorCount=1,DescriptorType=VkDescriptorType.StorageBuffer,BufferInfo=&bi},
                    new VkWriteDescriptorSet{DstSet=set,DstBinding=1,DescriptorCount=1,DescriptorType=VkDescriptorType.StorageBuffer,BufferInfo=&oi}],[]);
                slots[i]=new(input,output,set,capacity,verify);
            }
        }
        catch{while(cleanup.TryPop(out var undo))undo();throw;}
    }

    public int Prepare(int slot,RockIndirectPlan? plan,PebbleLod? lod,Matrix4x4 view,bool wireframe)
    {
        var s=slots[slot];s.Count=0;
        if(plan is null||lod is null||wireframe)return 0;
        var entries=new Span<RockIndirectPlan.Entry>((void*)s.Input.Mapped,Capacity);
        int count=plan.Fill(lod.Chosen,entries);
        if(count<=0||!RockIndirectPlan.TryPush(view,count,out s.Push))return 0;
        s.Count=count;
        if(s.Expected is {} expected)
        {
            var marker=new RockIndirectPlan.Command{VertexCount=uint.MaxValue,InstanceCount=uint.MaxValue,FirstVertex=uint.MaxValue,FirstInstance=uint.MaxValue};
            new Span<RockIndirectPlan.Command>((void*)s.Output.Mapped,count).Fill(marker);
            for(int i=0;i<count;i++)expected[i]=RockIndirectPlan.Draw(entries[i],RockIndirectPlan.Visible(entries[i],s.Push));
        }
        return count;
    }

    public void Record(CommandBuffer cb,int slot)
    {
        var s=slots[slot];if(s.Count==0)return;
        cb.PipelineBarrier(VkPipelineStageFlags.HostBit,VkPipelineStageFlags.ComputeShaderBit,VkDependencyFlags.None,
            [new VkMemoryBarrier{SrcAccessMask=VkAccessFlags.HostWriteBit,DstAccessMask=VkAccessFlags.ShaderReadBit|VkAccessFlags.ShaderWriteBit}],[],[]);
        cb.BindPipeline(VkPipelineBindPoint.Compute,pipeline);cb.BindDescriptorSets(VkPipelineBindPoint.Compute,layout,0,[s.Set],[]);
        var push=s.Push;cb.PushConstants(layout,VkShaderStageFlags.ComputeBit,0,new ReadOnlySpan<byte>(&push,sizeof(RockIndirectPlan.Push)));
        cb.Dispatch((s.Count+63)/64,1,1);
        // Real compute → graphics indirect-consumption dependency. No camera culling is used in the shadow pass.
        var dest=VkPipelineStageFlags.DrawIndirectBit|(verify?VkPipelineStageFlags.HostBit:VkPipelineStageFlags.None);
        var access=VkAccessFlags.IndirectCommandReadBit|(verify?VkAccessFlags.HostReadBit:VkAccessFlags.None);
        cb.PipelineBarrier(VkPipelineStageFlags.ComputeShaderBit,dest,VkDependencyFlags.None,
            [new VkMemoryBarrier{SrcAccessMask=VkAccessFlags.ShaderWriteBit,DstAccessMask=access}],[],[]);
    }

    public bool Draw(CommandBuffer cb,int slot,VkBuffer vertices)
    {
        var s=slots[slot];if(s.Count==0)return false;
        cb.BindVertexBuffer(0,vertices);
        cb.DrawIndirect(s.Output.Handle,new ByteSize64(0),s.Count,new ByteSize32(16));
        return true;
    }

    // Only mark submitted work; an acquire/out-of-date or failed command must not bless stale bytes.
    public void Submitted(int slot){if(verify)slots[slot].Pending=slots[slot].Count;}

    public void VerifyCompleted(int slot)
    {
        var s=slots[slot];int n=s.Pending;
        if(n==0||s.Expected is not {} expected)return;
        var actual=new ReadOnlySpan<RockIndirectPlan.Command>((void*)s.Output.Mapped,n);int visible=0;
        for(int i=0;i<n;i++)
        {
            var a=actual[i];var e=expected[i];
            if(a.VertexCount!=e.VertexCount||a.InstanceCount!=e.InstanceCount||a.FirstVertex!=e.FirstVertex||a.FirstInstance!=e.FirstInstance)
                throw new InvalidDataException($"ROCK INDIRECT VERIFY failed slot={slot} draw={i}");
            visible+=(int)a.InstanceCount;
        }
        s.Pending=0;verifiedFrames++;verifiedCommands+=n;
        if(verifiedFrames==1||verifiedFrames%120==0)Console.WriteLine($"ROCK INDIRECT VERIFY PASS {verifiedFrames} frames / {verifiedCommands} exact commands; last {visible}/{n} visible slots");
    }

    public void Dispose()
    {
        try{if(verify){for(int i=0;i<slots.Length;i++)VerifyCompleted(i);Console.WriteLine($"ROCK INDIRECT VERIFY final {verifiedFrames} frames / {verifiedCommands} exact commands");}}
        finally{while(cleanup.TryPop(out var undo))undo();}
    }

    private Buffer Allocate(ulong bytes,VkBufferUsageFlags usage,bool mapped)
    {
        var buffer=device.CreateBuffer(new VkBufferCreateInfo{Size=new ByteSize((nuint)bytes),Usage=usage,SharingMode=VkSharingMode.Exclusive},null);
        VkDeviceMemory memory=default;bool allocated=false;bool didMap=false;
        try
        {
            var flags=mapped?VkMemoryPropertyFlags.HostVisibleBit|VkMemoryPropertyFlags.HostCoherentBit:VkMemoryPropertyFlags.DeviceLocalBit;
            memory=device.AllocateMemory(physical,buffer,flags,null);allocated=true;device.BindBufferMemory(buffer,memory,ByteSize.Zero);
            nint pointer=0;if(mapped){pointer=(nint)device.MapMemory<byte>(new MapInfo(memory){Region=new MapRegion{Size=new ByteSize((nuint)bytes)}});didMap=true;}
            cleanup.Push(()=>{if(didMap)device.UnmapMemory(memory);device.DestroyBuffer(buffer,null);device.FreeMemory(memory,null);});
            return new(buffer,memory,pointer,bytes);
        }
        catch{if(didMap)device.UnmapMemory(memory);device.DestroyBuffer(buffer,null);if(allocated)device.FreeMemory(memory,null);throw;}
    }
}
