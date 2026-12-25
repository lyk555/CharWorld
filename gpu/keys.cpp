// keys.node: which of the walking keys are down at this moment. A terminal tells of a key that goes down and of its repeats, never that it was let go.
//   front() the window that has the keyboard; held() 1 2 4 8 the arrows up, down, left, right, 16 32 64 128 W S A D, 256 shift. main.mjs asks only while its own window is in front.
#include <windows.h>
typedef struct napi_env__*napi_env;typedef struct napi_value__*napi_value;typedef struct napi_info__*napi_info;typedef napi_value(*napi_callback)(napi_env,napi_info);typedef int napi_status;
template<class F>static F node(const char*n){return(F)GetProcAddress(GetModuleHandleW(nullptr),n);}
static napi_value number(napi_env e,int i){static auto make=node<napi_status(*)(napi_env,int,napi_value*)>("napi_create_int32");napi_value v=nullptr;make(e,i,&v);return v;}
static napi_value front(napi_env e,napi_info){return number(e,(int)(INT_PTR)GetForegroundWindow());}
static napi_value held(napi_env e,napi_info){static const int K[]={VK_UP,VK_DOWN,VK_LEFT,VK_RIGHT,'W','S','A','D',VK_SHIFT};int m=0;for(int i=0;i<9;i++)if(GetAsyncKeyState(K[i])&0x8000)m|=1<<i;if((GetAsyncKeyState(VK_CONTROL)|GetAsyncKeyState(VK_MENU))&0x8000)m=0;return number(e,m);}
extern "C" __declspec(dllexport)napi_value napi_register_module_v1(napi_env e,napi_value x){auto fn=node<napi_status(*)(napi_env,const char*,size_t,napi_callback,void*,napi_value*)>("napi_create_function");auto set=node<napi_status(*)(napi_env,napi_value,const char*,napi_value)>("napi_set_named_property");napi_value v;fn(e,"front",5,front,nullptr,&v);set(e,x,"front",v);fn(e,"held",4,held,nullptr,&v);set(e,x,"held",v);return x;}
