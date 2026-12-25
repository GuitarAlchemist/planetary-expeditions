using System.Runtime.InteropServices;
using Brutal.ShaderCApi;
using PlanetaryExpeditions;

internal static class RockIndirectShaderCheck
{
    public static void Run(string folder,Action<string,bool,string> check)
    {
        string path=Path.Combine(folder,"rock-indirect.comp");
        byte[] Compile(Func<string,string>? mutate=null)=>ShaderSources.Compile(path,ShaderKind.ComputeShader,mutate);
        var shader=Compile();check("rock compute 48-byte entry, 16-byte draw, push offsets, local size, bindings and SSBO guards",Contract(shader),Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(shader)));
        check("wrong indirect command ABI refused",!Contract(Compile(s=>s.Replace("uint firstInstance; }","uint firstInstance; uint extra; }",StringComparison.Ordinal))),"16→20 byte stride");
        check("wrong compute workgroup refused",!Contract(Compile(s=>s.Replace("local_size_x=64","local_size_x=32",StringComparison.Ordinal))),"64→32");
        check("wrong output binding refused",!Contract(Compile(s=>s.Replace("binding=1","binding=2",StringComparison.Ordinal))),"");
        check("missing partial-group bounds guard refused",!Contract(Compile(s=>s.Replace("if(i>=view.count || i>=uint(entries.length()) || i>=uint(commands.length()))return;","",StringComparison.Ordinal))),"");
        check("rock compute shader replay byte-identical",shader.AsSpan().SequenceEqual(Compile()),"");
    }

    private static bool Contract(byte[] binary)
    {
        var w=MemoryMarshal.Cast<byte,uint>(binary);if(w.Length<5||w[0]!=0x07230203)return false;
        HashSet<uint> strides=[];Dictionary<uint,List<uint>> offsets=[];Dictionary<uint,uint> sets=[],bindings=[];bool local=false;int arrays=0;
        for(int i=5;i<w.Length;)
        {
            int n=(int)(w[i]>>16),op=(int)(w[i]&65535);if(n<1||i+n>w.Length)return false;
            if(op==16&&n==6&&w[i+2]==17&&w[i+3]==64&&w[i+4]==1&&w[i+5]==1)local=true;
            if(op==71&&n==4&&w[i+2]==6)strides.Add(w[i+3]);
            if(op==71&&n==4&&w[i+2]==34)sets[w[i+1]]=w[i+3];
            if(op==71&&n==4&&w[i+2]==33)bindings[w[i+1]]=w[i+3];
            if(op==72&&n==5&&w[i+3]==35){if(!offsets.TryGetValue(w[i+1],out var o))offsets[w[i+1]]=o=[];o.Add(w[i+4]);}
            if(op==68)arrays++;
            i+=n;
        }
        return local&&strides.IsSupersetOf(new uint[]{16,48})&&offsets.Values.Any(o=>o.SequenceEqual(new uint[]{0,4,8,12}))&&
            offsets.Values.Any(o=>o.SequenceEqual(new uint[]{0,16,32}))&&offsets.Values.Any(o=>o.SequenceEqual(new uint[]{0,96}))&&arrays>=2&&
            bindings.Where(b=>sets.GetValueOrDefault(b.Key,uint.MaxValue)==0).Select(b=>b.Value).Order().SequenceEqual(new uint[]{0,1});
    }
}
