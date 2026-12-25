// text.node: one letter as a terminal shows it (DirectWrite, with the system's own fallback for what the font has not), white on black, one byte a pixel.
//   glyph(units Uint16Array, em, width, height, base, bold, out Uint8Array(width*height))
#include <windows.h>
#include <d2d1.h>
#include <dwrite.h>
#include <wrl/client.h>
#include <string>
using Microsoft::WRL::ComPtr;
typedef struct napi_env__*napi_env;typedef struct napi_value__*napi_value;typedef struct napi_info__*napi_info;typedef napi_value(*napi_callback)(napi_env,napi_info);typedef int napi_status;
// (what of node is called is asked of the program that runs this)
template<class F>static F node(const char*n){return(F)GetProcAddress(GetModuleHandleW(nullptr),n);}
static ComPtr<ID2D1Factory>D;static ComPtr<IDWriteFactory>W;static ComPtr<ID2D1DCRenderTarget>T;static ComPtr<ID2D1SolidColorBrush>B;static HDC dc;static HBITMAP bmp;static DWORD*px;static int bw,bh;
static bool ready(int w,int h){
  if(!T){if(FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED,D.GetAddressOf()))||FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED,__uuidof(IDWriteFactory),(IUnknown**)W.GetAddressOf())))return false;
    auto p=D2D1::RenderTargetProperties(D2D1_RENDER_TARGET_TYPE_SOFTWARE,D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM,D2D1_ALPHA_MODE_IGNORE),96,96);if(FAILED(D->CreateDCRenderTarget(&p,T.GetAddressOf())))return false;
    T->CreateSolidColorBrush(D2D1::ColorF(1,1,1),B.GetAddressOf());T->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);dc=CreateCompatibleDC(nullptr);}
  if(w>bw||h>bh){bw=w>bw?w:bw;bh=h>bh?h:bh;BITMAPINFO i={};i.bmiHeader={sizeof(BITMAPINFOHEADER),bw,-bh,1,32,BI_RGB};HBITMAP b=CreateDIBSection(dc,&i,DIB_RGB_COLORS,(void**)&px,nullptr,0);if(!b)return false;SelectObject(dc,b);if(bmp)DeleteObject(bmp);bmp=b;}
  return true;}
static napi_value glyph(napi_env e,napi_info info){napi_value a[7];size_t n=7;node<napi_status(*)(napi_env,napi_info,size_t*,napi_value*,napi_value*,void**)>("napi_get_cb_info")(e,info,&n,a,nullptr,nullptr);
  auto arr=node<napi_status(*)(napi_env,napi_value,int*,size_t*,void**,napi_value*,size_t*)>("napi_get_typedarray_info");auto num=node<napi_status(*)(napi_env,napi_value,double*)>("napi_get_value_double");
  auto bad=[&](const char*m){node<napi_status(*)(napi_env,const char*,const char*)>("napi_throw_error")(e,nullptr,m);return(napi_value)nullptr;};
  int t=0;size_t len=0,room=0;void*s=nullptr,*o=nullptr;double v[5]={};if(n<7||arr(e,a[0],&t,&len,&s,nullptr,nullptr)||arr(e,a[6],&t,&room,&o,nullptr,nullptr))return bad("glyph(units, em, width, height, base, bold, out)");for(int i=0;i<5;i++)if(num(e,a[i+1],v+i))return bad("a number was expected");
  int w=(int)v[1],h=(int)v[2];if(w<1||h<1||w>4096||h>512||room<(size_t)w*h)return bad("out is too small");if(!ready(w,h))return bad("there is no DirectWrite here");
  ComPtr<IDWriteTextFormat>f;if(FAILED(W->CreateTextFormat(L"Cascadia Mono",nullptr,v[4]?DWRITE_FONT_WEIGHT_BOLD:DWRITE_FONT_WEIGHT_NORMAL,DWRITE_FONT_STYLE_NORMAL,DWRITE_FONT_STRETCH_NORMAL,(float)v[0],L"zh-cn",f.GetAddressOf())))return bad("no font");
  f->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);f->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);f->SetLineSpacing(DWRITE_LINE_SPACING_METHOD_UNIFORM,(float)h,(float)v[3]);
  RECT r={0,0,bw,bh};if(FAILED(T->BindDC(dc,&r)))return bad("nothing to draw on");T->BeginDraw();T->Clear(D2D1::ColorF(0,0,0));T->DrawText((const WCHAR*)s,(UINT32)len,f.Get(),D2D1::RectF(0,0,(float)w,(float)h),B.Get(),D2D1_DRAW_TEXT_OPTIONS_CLIP);if(FAILED(T->EndDraw())){T.Reset();return bad("the letter was not drawn");}
  GdiFlush();for(int y=0;y<h;y++)for(int x=0;x<w;x++)((BYTE*)o)[y*w+x]=(BYTE)(px[y*bw+x]>>8);return nullptr;}
extern "C" __declspec(dllexport)napi_value napi_register_module_v1(napi_env e,napi_value x){napi_value v;node<napi_status(*)(napi_env,const char*,size_t,napi_callback,void*,napi_value*)>("napi_create_function")(e,"glyph",5,glyph,nullptr,&v);node<napi_status(*)(napi_env,napi_value,const char*,napi_value)>("napi_set_named_property")(e,x,"glyph",v);return x;}
