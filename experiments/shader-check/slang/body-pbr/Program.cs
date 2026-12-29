using System.Numerics;
static class Program
{
 static float[] Arr(Vector3 v)=>[v.X,v.Y,v.Z];
 static double Dot(float[] a,float[] b)=>a.Zip(b,(x,y)=>(double)x*y).Sum();
 static double Smooth(double a,double b,double x){double t=Math.Clamp((x-a)/(b-a),0,1);return t*t*(3-2*t);}
 static double Mix(double a,double b,double t)=>a*(1-t)+b*t;
 static double[] Oracle(float[] color,float[] rm,float[] n,float[] v,float[] l,float vis)
 {
   var nn=n.Select(x=>(double)x*(Dot(n,v)<0?-1:1)).ToArray();var vv=v.Select(x=>(double)x).ToArray();var ll=l.Select(x=>(double)x).ToArray();double dot(double[] a,double[] b)=>a.Zip(b,(x,y)=>x*y).Sum();var h=vv.Zip(ll,(x,y)=>x+y).ToArray();double norm=Math.Sqrt(dot(h,h));h=h.Select(x=>x/norm).ToArray();
   double nv=Math.Max(.001,dot(nn,vv)),nl=Math.Max(0,dot(nn,ll)),nh=Math.Max(0,dot(nn,h)),hv=Math.Max(0,dot(h,vv));double r=Math.Clamp(rm[0],.08,1),m=rm[1],a2=Math.Pow(r,4),d=nh*nh*(a2-1)+1,distribution=a2/(Math.PI*d*d),k=Math.Pow(r+1,2)/8,mask=nv/(nv*(1-k)+k)*nl/(nl*(1-k)+k);
   var rr=vv.Select((x,i)=>-x+2*dot(vv,nn)*nn[i]).ToArray();double sky=Smooth(-.4,.6,rr[1]),day=Smooth(-.15,.22,ll[1]),refsky=Smooth(-.14,.22,rr[1]),sun=Math.Pow(Math.Max(0,dot(rr,ll)),Mix(12,2,r));double[] low=[.10,.070,.052],high=[.29,.24,.20],roughFill=[.16,.13,.105],night=[.025,.032,.053],tint=[.105,.059,.030];var outp=new double[3];
   for(int i=0;i<3;i++){double f0=Mix(.04,color[i],m),f=f0+(1-f0)*Math.Pow(1-hv,5),spec=f*distribution*mask/Math.Max(.01,4*nv*nl),diffuse=(1-m)*(1-f)*color[i]/Math.PI;double direct=(diffuse+spec)*3.45*nl*vis*Smooth(-.012,.018,ll[1]);double fill=Mix(Mix(low[i],high[i],sky),roughFill[i],r*.7)*Mix(night[i],1,day)+tint[i]*day*refsky*sun;double ambient=color[i]*(1-m)*(.07+.08*Math.Max(nn[1],0))*Mix(night[i],1,day)+fill*(f0+(1-f0)*Math.Pow(1-nv,5));outp[i]=direct+ambient;}
   return outp;
 }
 static void Main(string[] args)
 {
   string d=args[0];bool mutant=args.Length>1&&args[1]=="mutant";var rng=new Random(8541);int cases=0;double max=0,maxRelative=0,cross=0;
   {
     string su="";var g=new SpirvMath(File.ReadAllBytes(Path.Combine(d,"math"+su+".spv")));var s=new SpirvMath(File.ReadAllBytes(Path.Combine(d,mutant?"mutant-rough.spv":"body"+su+".spv")));
     for(int j=0;j<1536;j++){
       var albedo=new float[]{(float)rng.NextDouble(),(float)rng.NextDouble(),(float)rng.NextDouble()};float[] rm=[new[]{0f,.08f,.12f,.3f,.6f,1f}[j%6],new[]{0f,.1f,.25f,.5f,.75f,1f}[j%6]];var n=Arr(Vector3.Normalize(new Vector3((float)rng.NextDouble()-.5f,(float)rng.NextDouble()-.5f,(float)rng.NextDouble()-.5f)));var v=Arr(Vector3.Normalize(new Vector3((float)rng.NextDouble()-.5f,(float)rng.NextDouble()-.5f,(float)rng.NextDouble()-.5f)));float ang=new[]{-.22f,-.01f,-.003f,0f,.003f,.01f,.22f,.7f}[j%8];var l=Arr(Vector3.Normalize(new Vector3(MathF.Sqrt(1-ang*ang),ang,0)));float vis=(j%10)/9f;
       if(j<24){
         float[] horizons=[-.15f,-.012f,0,.018f,.22f,.7f];float y=horizons[j%6];l=Arr(Vector3.Normalize(new Vector3(MathF.Sqrt(1-y*y),y,0)));n=Arr(j/6%2==0?Vector3.UnitY:-Vector3.UnitY);
         v=j<12?Arr(Vector3.UnitY):Arr(Vector3.Normalize(new Vector3(-l[0],-l[1],.001f))); // near antiparallel, not undefined exact opposite
         rm[1]=(j%6)/5f;vis=j%2==0?0f:1f;
       }
       var expected=Oracle(albedo,rm,n,v,l,vis);var ga=g.Call("shadeBody",albedo,rm,n,v,l,[vis]);var sa=s.Call("shadeBody",albedo,rm,n,v,l,[vis]);
       for(int i=0;i<3;i++){double a=Math.Max(Math.Abs(ga[i]-expected[i]),Math.Abs(sa[i]-expected[i]));max=Math.Max(max,a);maxRelative=Math.Max(maxRelative,a/Math.Max(1e-6,Math.Abs(expected[i])));cross=Math.Max(cross,Math.Abs(ga[i]-sa[i]));if(!float.IsFinite(ga[i])||!float.IsFinite(sa[i])||a>Math.Max(2e-5,Math.Abs(expected[i])*1e-3)||Math.Abs(ga[i]-sa[i])>Math.Max(2e-5,Math.Abs(expected[i])*1e-3)){if(mutant){Console.WriteLine($"PASS actual wrong roughness mutant refused case {j} channel {i} expected={expected[i]} GLSL={ga[i]} Slang={sa[i]}");return;}throw new Exception($"numeric RED case {j} channel {i} expected={expected[i]} GLSL={ga[i]} Slang={sa[i]}");}}cases++;
     }
   }
   if(mutant)throw new Exception("wrong math passed unexpectedly");Console.WriteLine($"PASS {cases} compiled shading-function cases, max abs {max:R} rel {maxRelative:R} cross {cross:R}. Body-only selected public specialization; texture sample, shadows, derivatives, raster NOT_MEASURED.");
 }
}
