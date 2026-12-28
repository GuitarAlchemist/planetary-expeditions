import ctypes as C, pathlib as P, hashlib, struct, json, os
import argparse, subprocess
ap=argparse.ArgumentParser();ap.add_argument('--repo',required=True);ap.add_argument('--slangc',required=True);ap.add_argument('--shaderc',required=True);ap.add_argument('--spirv-tools',required=True);ap.add_argument('--generated-contract-dir',required=True);ap.add_argument('--output',required=True);args=ap.parse_args()
D=P.Path(args.output).resolve();D.mkdir(exist_ok=False);R=P.Path(args.repo).resolve()/'src/PlanetaryExpeditions';N=P.Path(args.shaderc).resolve().parent;source=P.Path(__file__).resolve().parent

def pin(p,h):
 x=p.read_bytes();assert hashlib.sha256(x).hexdigest().upper()==h,(p,'pin');return x

def public_blob(p,h):
 x=p.read_bytes().replace(b'\r\n',b'\n');assert hashlib.sha1(b'blob '+str(len(x)).encode()+b'\0'+x).hexdigest()==h,(p,'public blob');return x
stock=public_blob(R/'shaders/pilot/ingenuity.frag','32a89fd07e282dad2f5b650ecc212b1894c7be8c').decode();public_blob(R/'VulkanRenderer.BodyMaterials.cs','6145407a96ba485059dd78bd8730e50f66a7b452');public_blob(R/'shaders/TerrainShaderContract.props','7202173f9da32697d566fcdd2c3792326c88a01d');public_blob(R/'shaders/TerrainShaderContract.targets','8cbdcb13ec188c1a81f8ad6f301f4102434737cf');public_blob(R/'PilotShaderSources.cs','9fbb0373a5ce8dfc3123a1a053548f08c795c6e3');public_blob(R/'ShaderSources.cs','95508e143bf5f18d6e85832a070b145328ff34c2')
contract=pin(P.Path(args.generated_contract_dir)/'terrain-contract.glsl','80A4AA2A5766C6E5932E573A50EB9F2A10F1F6E2BA9BDE091D4B5C88F3DCA53B').decode();hlsl=P.Path(args.generated_contract_dir)/'terrain-contract.hlsli';pin(hlsl,'8F0C2CDD21AFBA404960A465F8BAA0D1C3542A56527BEA2CEB837C4791F92C46');pin(P.Path(args.shaderc),'681F2F6BA07F2D3F1D85A8FB29E469F639FCB2A502FE3F746A9F76AD28A65321');pin(P.Path(args.spirv_tools),'5C884A013FEFADE2E11523DE2941B4E0A6C80002D5FEE4EC76A0C0D4019440F1');
compiler=P.Path(args.slangc).resolve();pin(compiler,'C5731F3F70A4FB75E1DCE5962AB5931FF2F848B9C085D6849F898518B39E206C');pin(compiler.parent/'slang-compiler.dll','E30E2C4C62F9A111A370DF3DA7FFE78D686B4D33C084650F4C3569FBA45CBFB2');pin(compiler.parent/'slang-glslang.dll','08087AC4CD660DD6ED25FA72A045165D4C710251698C5757C88AAB957200C543');pin(compiler.parent/'slang-glsl-module.dll','D93435323D532D75BB1212C79C9BDC600CF53D1F8A3D877494EC087E364A7CA3')
assert subprocess.check_output([str(compiler),'-version'],text=True,stderr=subprocess.STDOUT).strip()=='2026.24.2'
def slang(src,name):
 subprocess.run([str(compiler),str(src),'-target','spirv','-profile','spirv_1_3','-entry','main','-stage','fragment','-emit-spirv-directly','-O0','-g1','-I',str(hlsl.parent),'-o',str(D/name)],check=True)
slang(source/'body.slang','body.spv');body=(source/'body.slang').read_text();
for label,old,new in [('rough','float a=rough*rough,a2=a*a','float a=rough,a2=a*a'),('binding','[[vk::binding(1,1)]]','[[vk::binding(4,1)]]'),('flat','nointerpolation float material','float material')]:
 assert body.count(old)==1;mut=D/('mutant-'+label+'.slang');mut.write_text(body.replace(old,new),encoding='utf8');slang(mut,'mutant-'+label+'.spv')
with os.add_dll_directory(str(N)):
 sc=C.CDLL(str(P.Path(args.shaderc).resolve()));sv=C.CDLL(str(P.Path(args.spirv_tools).resolve()))
def bind(lib,n,arg,ret):
 f=getattr(lib,n);f.argtypes=arg;f.restype=ret;return f
p=C.c_void_p; z=C.c_size_t; i=C.c_int; b=C.c_char_p; u=C.c_uint32
init=bind(sc,'shaderc_compiler_initialize',[],p);options=bind(sc,'shaderc_compile_options_initialize',[],p);comp=bind(sc,'shaderc_compile_into_spv',[p,b,z,i,b,b,p],p);status=bind(sc,'shaderc_result_get_compilation_status',[p],i);error=bind(sc,'shaderc_result_get_error_message',[p],b);length=bind(sc,'shaderc_result_get_length',[p],z);data=bind(sc,'shaderc_result_get_bytes',[p],p);rr=bind(sc,'shaderc_result_release',[p],None);rc=bind(sc,'shaderc_compiler_release',[p],None);ro=bind(sc,'shaderc_compile_options_release',[p],None)
def compile_glsl(src,name,kind=1):
 x=src.encode();c=init();o=options();r=comp(c,x,len(x),kind,name.encode(),b'main',o)
 try:
  assert status(r)==0,error(r).decode(); out=C.string_at(data(r),length(r));(D/name).write_bytes(out);return out
 finally:rr(r);ro(o);rc(c)
parse=bind(sv,'spvParseTargetEnv',[b,C.POINTER(i)],C.c_bool);ctx=bind(sv,'spvContextCreate',[i],p);valid=bind(sv,'spvValidateBinary',[p,C.POINTER(u),z,C.POINTER(p)],i);destroy=bind(sv,'spvContextDestroy',[p],None);diagdestroy=bind(sv,'spvDiagnosticDestroy',[p],None)
def validate(raw):
 env=i();assert parse(b'vulkan1.1',C.byref(env));c=ctx(env);diag=p();words=(u*(len(raw)//4)).from_buffer_copy(raw);ret=valid(c,words,len(words),C.byref(diag));
 if diag:diagdestroy(diag)
 destroy(c);assert ret==0,('SPIRV-Tools validator',ret)
def interface(raw):
 a=struct.unpack('<%dI'%(len(raw)//4),raw); op=[];at=5
 while at<len(a):
  n=a[at]>>16;k=a[at]&65535;assert n>0 and at+n<=len(a);op.append((k,a[at+1:at+n]));at+=n
 dec={};mdec={};typ={};var={};cap=[];entry=[]
 for k,a in op:
  if k==17:cap.append(a[0])
  elif k==15:entry.append((a[0],a[1]))
  elif k==71:dec.setdefault(a[0],{})[a[1]]=a[2:]
  elif k==72:mdec.setdefault(a[0],{}).setdefault(a[1],{})[a[2]]=a[3:]
  elif k in (22,23,24,25,26,27,28,29,30,32):typ[a[0]]=(k,a[1:])
  elif k==59:var[a[1]]=(a[0],a[2])
 def t(id):
  k,a=typ[id];return {22:lambda:['float',a[0]],23:lambda:['vec',a[1],t(a[0])],24:lambda:['mat',a[1],t(a[0])],25:lambda:['image',t(a[0]),*a[1:]],26:lambda:['sampler'],27:lambda:['combined',t(a[0])],30:lambda:['struct',*[t(v) for v in a]],32:lambda:t(a[1])}[k]()
 ins={};outs={};res={};push=[]
 for v,(ptr,storage) in var.items():
  d=dec.get(v,{});k,pa=typ[ptr];base=pa[1]
  if storage in (1,3) and 30 in d:(ins if storage==1 else outs)[d[30][0]]=[t(base),14 in d]
  elif storage==0 and 33 in d:res[(d.get(34,(0,))[0],d[33][0])]=t(base)
  elif storage==9:push.append((t(base),mdec[base]))
 return dict(cap=cap,entry=[x[0] for x in entry],inputs=ins,outputs=outs,resources={str(k):v for k,v in res.items()},push=push)
# Depth=2 is explicitly unspecified, not a depth comparison mode: match each actual sample opcode to declared descriptor via OpLoad.
def sampling(raw):
 a=struct.unpack('<%dI'%(len(raw)//4),raw);at=5;dec={};loads={};samples=[];op=[]
 while at<len(a):
  n=a[at]>>16;k=a[at]&65535;x=a[at+1:at+n];op.append((k,x));at+=n
  if k==71:dec.setdefault(x[0],{})[x[1]]=x[2:]
  elif k==61:loads[x[1]]=x[2]
 for k,x in op:
  if k in (87,88,89,90,91,92,93,94):
   v=loads.get(x[2]);d=dec.get(v,{});samples.append([k,d.get(34,(0,))[0],d.get(33,(-1,))[0]])
 return samples
for _ in range(1):
 suf=''
 src=stock.replace('#include "../terrain-contract.glsl"',contract);defs='#define INGENUITY_LAYER material\n#define INGENUITY_PROBE false\n#define INGENUITY_ENVIRONMENT false\n#define INGENUITY_SCENE_ENVIRONMENT true\n#define ROVER_BODY_MATERIALS\n';src=src.replace('#version 450\n','#version 450\n'+defs,1) if '#version 450\n' in src else src.replace('#version 450\r\n','#version 450\r\n'+defs,1)
 (D/('original'+suf+'.frag')).write_text(src,encoding='utf8');g=compile_glsl(src,'original'+suf+'.spv');s=(D/('body'+suf+'.spv')).read_bytes();validate(g);validate(s);gi,si=interface(g),interface(s);ss=sampling(s);gs=sampling(g)
 print('sampling',suf,gs,ss,flush=True)
 assert gi['inputs']==si['inputs'] and gi['outputs']==si['outputs'] and gi['entry']==si['entry']==[4] and gi['push']==si['push'] and sorted(gi['cap'])==sorted(si['cap'])
 for key in ('(1, 0)','(1, 1)'):
  a=gi['resources'][key];b=si['resources'][key];assert a[0]==b[0]=='combined' and a[1][3]==0 and b[1][3]==2 and a[1][:3]+a[1][4:]==b[1][:3]+b[1][4:]
 assert gi['resources']['(0, 0)']==si['resources']['(0, 0)']; assert set(si['resources'])=={'(0, 0)','(1, 0)','(1, 1)'}
 assert sorted(ss)==[[87,1,0],[87,1,1],[89,0,0]] # implicit color x2, implicit Dref shadow
 assert all(x in gs for x in ss)
 (D/('abi-reviewed'+suf+'.json')).write_text(json.dumps({'glsl':gi,'slang':si,'glslSamples':gs,'slangSamples':ss},indent=2));print('PASS host ABI compatible with explicit unspecified-depth exception and exact sampling opcodes',suf,flush=True)
 # Extract real production algebra from exact source, no duplicate typed GLSL math. Only remove inactive environment branch & replace measured texture/shadow/normal inputs by witness arguments.
 start=stock.index('    vec3 h = normalize(v+l);');end=stock.index('    outColor=vec4(direct+ambient,1.0);');math=stock[start:end].replace('sunlight()','visibility').replace('    if (INGENUITY_ENVIRONMENT) fill = reflectedEnvironment(reflect(-v,n),rough);','').replace('    if (INGENUITY_SCENE_ENVIRONMENT)','    if (true)')
 fres=stock[stock.index('vec3 schlick('):stock.index('// Look up indirect reflection')]
 glsl='#version 450\nlayout(location=0) in vec4 fixture;layout(location=0) out vec4 outColor;\nconst float Pi=3.14159265;\n'+fres+'\nvec3 shadeBody(vec3 albedo,vec2 roughMetal,vec3 geometric,vec3 v,vec3 l,float visibility){if(dot(geometric,v)<0)geometric=-geometric;vec3 n=geometric;\n'+math+ 'return direct+ambient;}'+'\nvoid main(){outColor=vec4(shadeBody(fixture.rgb,vec2(.4,0),vec3(0,1,0),normalize(vec3(.2,1,.3)),normalize(vec3(.3,1,.4)),fixture.a),1);}\n';(D/('math'+suf+'.frag')).write_text(glsl,encoding='utf8');validate(compile_glsl(glsl,'math'+suf+'.spv'))
good=interface((D/'body.spv').read_bytes())
for name,field in [('binding','resources'),('flat','inputs')]:
 raw=(D/('mutant-'+name+'.spv')).read_bytes();validate(raw);assert interface(raw)[field]!=good[field];print('PASS actual compiled ABI mutant',name)
validate((D/'mutant-rough.spv').read_bytes())
