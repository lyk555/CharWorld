// eye.node: the graphics card as node sees it. Its words: open, put (a table the shader reads), patch (a part of one), sun (the shadow of the world), draw (a whole
// screen of characters), page (what the console takes our letters for). What the tables hold is said in eye.hlsl and laid out in engine/eye.mjs; nothing here knows what a world is.
// One device for each thread that loads it. Node's own interface is asked for by name, so that nothing but the Windows SDK is needed to build this.
#define NOMINMAX
#include <windows.h>
#include <d3d11_1.h>
#include <dxgi1_6.h>
#include <wrl/client.h>
#include <string>
#include <cstring>
#include "out/vs.h"
#include "out/ps.h"
#include "out/vsThick.h"
#include "out/psThick.h"
#include "out/cells.h"
#include "out/shade.h"
#include "out/stand.h"
#include "out/cast.h"
#include "out/folk.h"
#include "out/drawn.h"
#include "out/drop.h"
using Microsoft::WRL::ComPtr;
typedef struct napi_env__*napi_env;typedef struct napi_value__*napi_value;typedef struct napi_info__*napi_info;typedef napi_value(*napi_callback)(napi_env,napi_info);typedef int napi_status;
#define NODE(ret,name,...) static ret(*name)(__VA_ARGS__)=(ret(*)(__VA_ARGS__))GetProcAddress(GetModuleHandleW(nullptr),#name);
NODE(napi_status,napi_get_cb_info,napi_env,napi_info,size_t*,napi_value*,napi_value*,void**)
NODE(napi_status,napi_create_function,napi_env,const char*,size_t,napi_callback,void*,napi_value*)
NODE(napi_status,napi_set_named_property,napi_env,napi_value,const char*,napi_value)
NODE(napi_status,napi_get_typedarray_info,napi_env,napi_value,int*,size_t*,void**,napi_value*,size_t*)
NODE(napi_status,napi_get_value_int32,napi_env,napi_value,int*)
NODE(napi_status,napi_create_string_utf8,napi_env,const char*,size_t,napi_value*)
NODE(napi_status,napi_create_int32,napi_env,int,napi_value*)
NODE(napi_status,napi_throw_error,napi_env,const char*,const char*)
NODE(napi_status,napi_add_env_cleanup_hook,napi_env,void(*)(void*),void*)

enum{GIVEN=16,SEEN=16,SHADE=17,CELL=18,FOOT=19,FACE=20,ROUGHS=21,WEAR=22,BURN=23,SHEET=24,SLOTS=25}; // the tables that are put, then what is made here, then three more that are put: what lies on the town, what burnt in it, the pictures of those who live there
struct Table{ComPtr<ID3D11Buffer>b;ComPtr<ID3D11ShaderResourceView>v;size_t room=0,stride=0;};
struct Eye{
  ComPtr<ID3D11Device>d;ComPtr<ID3D11DeviceContext>c;std::string name;Table t[SLOTS];ComPtr<ID3D11Buffer>view,now,one,out,back;ComPtr<ID3D11UnorderedAccessView>outU,cellU,footU;
  ComPtr<ID3D11VertexShader>vs;ComPtr<ID3D11PixelShader>ps;ComPtr<ID3D11ComputeShader>cells,shade,stand,cast,folk,drawn,drop;ComPtr<ID3D11RasterizerState>rs;ComPtr<ID3D11DepthStencilState>ds;
  struct Sheet{ComPtr<ID3D11RenderTargetView>r,r2;ComPtr<ID3D11DepthStencilView>z;ComPtr<ID3D11ShaderResourceView>v,v2;int w=0,h=0;}seen,shadow,rough;ComPtr<ID3D11VertexShader>vsThick;ComPtr<ID3D11PixelShader>psThick;int cols=0,rows=0,feet=0;
};
static thread_local Eye*E=nullptr;
struct Bad{const char*what;HRESULT h;};
static void ok(HRESULT h,const char*what){if(FAILED(h))throw Bad{what,h};}
static ComPtr<ID3D11Buffer>constant(size_t n){D3D11_BUFFER_DESC b{(UINT)((n+15)&~15),D3D11_USAGE_DEFAULT,D3D11_BIND_CONSTANT_BUFFER};ComPtr<ID3D11Buffer>r;ok(E->d->CreateBuffer(&b,nullptr,&r),"constants");return r;}
static void store(int slot,size_t n,size_t stride,bool write,ID3D11UnorderedAccessView**u){Table&t=E->t[slot];D3D11_BUFFER_DESC b{(UINT)n,D3D11_USAGE_DEFAULT,(UINT)(D3D11_BIND_SHADER_RESOURCE|(write?D3D11_BIND_UNORDERED_ACCESS:0)),0,(UINT)(stride?D3D11_RESOURCE_MISC_BUFFER_STRUCTURED:D3D11_RESOURCE_MISC_BUFFER_ALLOW_RAW_VIEWS),(UINT)stride};
  t.v.Reset();t.b.Reset();t.room=0;/* (should it not be made, there is no table: what is put next asks for one again, and does not write into nothing) */ok(E->d->CreateBuffer(&b,nullptr,&t.b),"a table");D3D11_SHADER_RESOURCE_VIEW_DESC v{};if(stride){v.ViewDimension=D3D11_SRV_DIMENSION_BUFFER;v.Buffer.NumElements=(UINT)(n/stride);}else{v.Format=DXGI_FORMAT_R32_TYPELESS;v.ViewDimension=D3D11_SRV_DIMENSION_BUFFEREX;v.BufferEx.NumElements=(UINT)(n/4);v.BufferEx.Flags=D3D11_BUFFEREX_SRV_FLAG_RAW;}
  ok(E->d->CreateShaderResourceView(t.b.Get(),&v,&t.v),"a table's view");if(write)ok(E->d->CreateUnorderedAccessView(t.b.Get(),nullptr,u),"a table to write");t.room=n;t.stride=stride;}
static void fill(int slot,const void*p,size_t n,size_t stride){Table&t=E->t[slot];if(t.room<n||t.stride!=stride){size_t room=slot==9||slot==10?std::max(n*2,stride*64):n;store(slot,std::max(room,stride?stride:(size_t)16),stride,false,nullptr);}if(!n)return;D3D11_BOX b{0,0,0,(UINT)n,1,1};E->c->UpdateSubresource(t.b.Get(),0,&b,p,0,0);}
static void sheet(Eye::Sheet&s,int w,int h,bool faces,DXGI_FORMAT form=DXGI_FORMAT_R32G32_UINT){if(s.w==w&&s.h==h)return;s=Eye::Sheet();D3D11_TEXTURE2D_DESC t{(UINT)w,(UINT)h,1,1,form,{1,0},D3D11_USAGE_DEFAULT,D3D11_BIND_RENDER_TARGET|D3D11_BIND_SHADER_RESOURCE};ComPtr<ID3D11Texture2D>a,z;ok(E->d->CreateTexture2D(&t,nullptr,&a),"a sheet");ok(E->d->CreateRenderTargetView(a.Get(),nullptr,&s.r),"a sheet");ok(E->d->CreateShaderResourceView(a.Get(),nullptr,&s.v),"a sheet");if(faces){ComPtr<ID3D11Texture2D>f;ok(E->d->CreateTexture2D(&t,nullptr,&f),"a sheet");ok(E->d->CreateRenderTargetView(f.Get(),nullptr,&s.r2),"a sheet");ok(E->d->CreateShaderResourceView(f.Get(),nullptr,&s.v2),"a sheet");}t.Format=DXGI_FORMAT_D32_FLOAT;t.BindFlags=D3D11_BIND_DEPTH_STENCIL;ok(E->d->CreateTexture2D(&t,nullptr,&z),"a depth sheet");ok(E->d->CreateDepthStencilView(z.Get(),nullptr,&s.z),"a depth sheet");s.w=w;s.h=h;}
// every solid's box, and inside it the ray's own answer
// thick: one ray a character, only what is melted, only how far it is; those of the picture then begin there (rough)
static void solids(Eye::Sheet&s,int prims,bool thick=false,Eye::Sheet*rough=nullptr){auto c=E->c.Get();const float none=thick?1e9f:0,zero[4]={none,none,none,none};c->ClearRenderTargetView(s.r.Get(),zero);c->ClearDepthStencilView(s.z.Get(),D3D11_CLEAR_DEPTH,1,0);D3D11_VIEWPORT v{0,0,(float)s.w,(float)s.h,0,1};c->RSSetViewports(1,&v);c->RSSetState(E->rs.Get());c->OMSetDepthStencilState(E->ds.Get(),0);
  c->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);c->IASetInputLayout(nullptr);c->VSSetShader(thick?E->vsThick.Get():E->vs.Get(),nullptr,0);c->PSSetShader(thick?E->psThick.Get():E->ps.Get(),nullptr,0);ID3D11Buffer*b[2]={E->view.Get(),E->now.Get()};c->VSSetConstantBuffers(0,2,b);c->PSSetConstantBuffers(0,2,b);
  ID3D11ShaderResourceView*r[GIVEN];for(int i=0;i<GIVEN;i++)r[i]=E->t[i].v.Get();c->VSSetShaderResources(0,GIVEN,r);c->PSSetShaderResources(0,GIVEN,r);ID3D11ShaderResourceView*begin=rough?rough->v.Get():nullptr,*burnt=E->t[BURN].v.Get();c->PSSetShaderResources(21,1,&begin);c->PSSetShaderResources(BURN,1,&burnt);ID3D11RenderTargetView*t[2]={s.r.Get(),s.r2.Get()};c->OMSetRenderTargets(2,t,s.z.Get());c->DrawInstanced(36,prims,0,0);t[0]=t[1]=nullptr;c->OMSetRenderTargets(2,t,nullptr);begin=nullptr;c->PSSetShaderResources(21,1,&begin);}
static void run(ID3D11ComputeShader*s,ID3D11UnorderedAccessView*a,ID3D11UnorderedAccessView*b,ID3D11UnorderedAccessView*f,int x,int y){auto c=E->c.Get();ID3D11ShaderResourceView*r[SLOTS]={};for(int i=0;i<GIVEN;i++)r[i]=E->t[i].v.Get();r[SEEN]=E->seen.v.Get();r[FACE]=E->seen.v2.Get();r[SHADE]=E->shadow.v.Get();r[CELL]=b?nullptr:E->t[CELL].v.Get();r[FOOT]=f?nullptr:E->t[FOOT].v.Get();r[WEAR]=E->t[WEAR].v.Get();r[BURN]=E->t[BURN].v.Get();r[SHEET]=E->t[SHEET].v.Get();
  ID3D11ShaderResourceView*no[SLOTS]={};ID3D11UnorderedAccessView*u[3]={a,b,f},*nu[3]={};c->CSSetUnorderedAccessViews(0,3,nu,nullptr);c->CSSetShaderResources(0,SLOTS,r);c->CSSetUnorderedAccessViews(0,3,u,nullptr);ID3D11Buffer*k[3]={E->view.Get(),E->now.Get(),E->one.Get()};c->CSSetConstantBuffers(0,3,k);c->CSSetShader(s,nullptr,0);c->Dispatch(x,y,1);c->CSSetUnorderedAccessViews(0,3,nu,nullptr);c->CSSetShaderResources(0,SLOTS,no);}

struct Given{void*p;size_t n;};
static const int WIDTH[]={1,1,1,2,2,4,4,4,8,8,8,2};
static Given bytes(napi_env e,napi_value v){int t=0;size_t n=0;void*p=nullptr;if(napi_get_typedarray_info(e,v,&t,&n,&p,nullptr,nullptr))throw Bad{"a typed array was expected",0};return{p,n*WIDTH[t]};}
static int whole(napi_env e,napi_value v){int i=0;napi_get_value_int32(e,v,&i);return i;}
template<napi_value(*F)(napi_env,napi_value*)>static napi_value safe(napi_env e,napi_info i){napi_value a[8]={};size_t n=8;napi_get_cb_info(e,i,&n,a,nullptr,nullptr);try{return F(e,a);}catch(const Bad&b){char s[200];HRESULT why=E&&E->d?E->d->GetDeviceRemovedReason():S_OK;sprintf_s(s,"eye: %s (%08lx, device %08lx)",b.what,(unsigned long)b.h,(unsigned long)why);napi_throw_error(e,nullptr,s);return nullptr;}}
static napi_value open(napi_env e,napi_value*){delete E;E=new Eye;ComPtr<IDXGIFactory6>f;ComPtr<IDXGIAdapter1>a;D3D_FEATURE_LEVEL want=D3D_FEATURE_LEVEL_11_0;bool soft=GetEnvironmentVariableA("CHARWORLD_SOFT",nullptr,0)>0;
  if(!soft&&SUCCEEDED(CreateDXGIFactory1(IID_PPV_ARGS(&f))))for(UINT i=0;!E->d&&SUCCEEDED(f->EnumAdapterByGpuPreference(i,DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE,IID_PPV_ARGS(&a)));i++){DXGI_ADAPTER_DESC1 q;a->GetDesc1(&q);if(q.Flags&DXGI_ADAPTER_FLAG_SOFTWARE)continue;if(SUCCEEDED(D3D11CreateDevice(a.Get(),D3D_DRIVER_TYPE_UNKNOWN,nullptr,0,&want,1,D3D11_SDK_VERSION,&E->d,nullptr,&E->c))){char s[256];WideCharToMultiByte(CP_UTF8,0,q.Description,-1,s,256,nullptr,nullptr);E->name=s;}}
  if(!E->d){ok(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_WARP,nullptr,0,&want,1,D3D11_SDK_VERSION,&E->d,nullptr,&E->c),"there is no way to draw");E->name="software";}
  auto d=E->d.Get();ok(d->CreateVertexShader(g_vs,sizeof g_vs,nullptr,&E->vs),"vs");ok(d->CreatePixelShader(g_ps,sizeof g_ps,nullptr,&E->ps),"ps");ok(d->CreateVertexShader(g_vsThick,sizeof g_vsThick,nullptr,&E->vsThick),"vsThick");ok(d->CreatePixelShader(g_psThick,sizeof g_psThick,nullptr,&E->psThick),"psThick");ok(d->CreateComputeShader(g_cells,sizeof g_cells,nullptr,&E->cells),"cells");ok(d->CreateComputeShader(g_shade,sizeof g_shade,nullptr,&E->shade),"shade");ok(d->CreateComputeShader(g_stand,sizeof g_stand,nullptr,&E->stand),"stand");ok(d->CreateComputeShader(g_cast,sizeof g_cast,nullptr,&E->cast),"cast");ok(d->CreateComputeShader(g_folk,sizeof g_folk,nullptr,&E->folk),"folk");ok(d->CreateComputeShader(g_drawn,sizeof g_drawn,nullptr,&E->drawn),"drawn");ok(d->CreateComputeShader(g_drop,sizeof g_drop,nullptr,&E->drop),"drop");
  D3D11_RASTERIZER_DESC r{D3D11_FILL_SOLID,D3D11_CULL_BACK,TRUE};r.DepthClipEnable=FALSE;ok(d->CreateRasterizerState(&r,&E->rs),"rs");D3D11_DEPTH_STENCIL_DESC z{TRUE,D3D11_DEPTH_WRITE_MASK_ALL,D3D11_COMPARISON_LESS};ok(d->CreateDepthStencilState(&z,&E->ds),"ds");E->view=constant(512);E->now=constant(512);E->one=constant(16);
  napi_value s;napi_create_string_utf8(e,E->name.c_str(),E->name.size(),&s);return s;}
static napi_value put(napi_env e,napi_value*a){Given g=bytes(e,a[1]);fill(whole(e,a[0]),g.p,g.n,whole(e,a[2]));return nullptr;}
// patch(slot, a typed array, where it begins in the table, in bytes)
static napi_value patch(napi_env e,napi_value*a){Table&t=E->t[whole(e,a[0])];Given g=bytes(e,a[1]);size_t at=(size_t)whole(e,a[2]);if(!t.b||at+g.n>t.room)throw Bad{"a table is too small for what is put into it",0};if(!g.n)return nullptr;D3D11_BOX b{(UINT)at,0,0,(UINT)(at+g.n),1,1};E->c->UpdateSubresource(t.b.Get(),0,&b,g.p,0,0);return nullptr;}
static void constants(napi_env e,napi_value v,ID3D11Buffer*b){Given g=bytes(e,v);char s[512]={};memcpy(s,g.p,std::min<size_t>(g.n,512));E->c->UpdateSubresource(b,0,nullptr,s,0,0);}
// sun(view, now, size, solids)
static napi_value sun(napi_env e,napi_value*a){constants(e,a[0],E->view.Get());constants(e,a[1],E->now.Get());int n=whole(e,a[2]);sheet(E->shadow,n,n,false);solids(E->shadow,whole(e,a[3]));return nullptr;}
// draw(view, now, columns, rows, solids, figures, the size of each figure's shadow and body in characters (its width less than nothing: it is drawn, not made of limbs), what comes back: 4 numbers a character)
static napi_value draw(napi_env e,napi_value*a){auto c=E->c.Get();int cols=whole(e,a[2]),rows=whole(e,a[3]),figs=whole(e,a[5]);Given rect=bytes(e,a[6]),out=bytes(e,a[7]);size_t n=(size_t)cols*rows*16;if(out.n<n)throw Bad{"too little room for the picture",0};
  if(cols!=E->cols||rows!=E->rows){E->cols=0;E->out.Reset();E->back.Reset();D3D11_BUFFER_DESC b{(UINT)n,D3D11_USAGE_DEFAULT,D3D11_BIND_UNORDERED_ACCESS,0,D3D11_RESOURCE_MISC_BUFFER_STRUCTURED,16};ok(E->d->CreateBuffer(&b,nullptr,&E->out),"the picture");ok(E->d->CreateUnorderedAccessView(E->out.Get(),nullptr,&E->outU),"the picture");b.Usage=D3D11_USAGE_STAGING;b.BindFlags=0;b.CPUAccessFlags=D3D11_CPU_ACCESS_READ;ok(E->d->CreateBuffer(&b,nullptr,&E->back),"the way back");store(CELL,(size_t)cols*rows*52,52,true,&E->cellU);E->cols=cols;E->rows=rows;}
  constants(e,a[0],E->view.Get());constants(e,a[1],E->now.Get());sheet(E->seen,cols*4,rows*8,true);sheet(E->rough,cols,rows,false,DXGI_FORMAT_R32_FLOAT);solids(E->rough,whole(e,a[4]),true);solids(E->seen,whole(e,a[4]),false,&E->rough);run(E->cells.Get(),nullptr,E->cellU.Get(),nullptr,(cols+7)/8,(rows+7)/8);run(E->shade.Get(),E->outU.Get(),nullptr,nullptr,cols,rows);
  if(figs){if(E->feet<figs){E->feet=figs+32;store(FOOT,(size_t)E->feet*32,16,true,&E->footU);}run(E->stand.Get(),nullptr,nullptr,E->footU.Get(),figs,1);const int*r=(const int*)rect.p;for(int pass=0;pass<2;pass++)for(int i=0;i<figs;i++){int w=r[i*4+pass*2],h=r[i*4+pass*2+1];const bool flat=w<0;if(flat)w=-w;if(!w||h<=0)continue;int k[4]={i};E->c->UpdateSubresource(E->one.Get(),0,nullptr,k,0,0);if(flat)run(pass?E->drawn.Get():E->drop.Get(),E->outU.Get(),nullptr,nullptr,pass?w:(w+3)/4,pass?h:(h+3)/4);else if(pass)run(E->folk.Get(),E->outU.Get(),nullptr,nullptr,w,h);else run(E->cast.Get(),E->outU.Get(),nullptr,nullptr,(w+3)/4,(h+3)/4);}}
  c->CopyResource(E->back.Get(),E->out.Get());D3D11_MAPPED_SUBRESOURCE m;ok(c->Map(E->back.Get(),0,D3D11_MAP_READ,0,&m),"the picture did not come back");memcpy(out.p,m.pData,n);c->Unmap(E->back.Get(),0);return nullptr;}
// page(65001): the console reads what is written to it as this code page; answers with the one before. 0 only asks
static napi_value page(napi_env e,napi_value*a){int was=(int)GetConsoleOutputCP(),want=whole(e,a[0]);if(want)SetConsoleOutputCP(want);napi_value v;napi_create_int32(e,was,&v);return v;}
extern "C" __declspec(dllexport)napi_value napi_register_module_v1(napi_env e,napi_value x){auto word=[&](const char*n,napi_callback f){napi_value v;napi_create_function(e,n,strlen(n),f,nullptr,&v);napi_set_named_property(e,x,n,v);};word("open",safe<open>);word("put",safe<put>);word("patch",safe<patch>);word("sun",safe<sun>);word("draw",safe<draw>);word("page",safe<page>);napi_add_env_cleanup_hook(e,[](void*){delete E;E=nullptr;},nullptr);return x;}
