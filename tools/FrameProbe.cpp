#define NOMINMAX
#include <windows.h>
#include <dxgi1_2.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <algorithm>
using Microsoft::WRL::ComPtr;
// Sample only a 24-pixel row through the mark and a 64-pixel row over
// a synthetic striped background. The test receives contrast and intensity only.
struct Probe {
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<IDXGIOutputDuplication> dupe;
    ComPtr<ID3D11Texture2D> stage;
    D3D11_BOX logo, bg;
    HRESULT init(int x,int y,int b){
        ComPtr<IDXGIFactory1> factory;
        HRESULT h=CreateDXGIFactory1(IID_PPV_ARGS(&factory));
        if(FAILED(h))return h;
        for(UINT i=0;;i++){
            ComPtr<IDXGIAdapter1> a;
            if(FAILED(factory->EnumAdapters1(i,&a)))return DXGI_ERROR_NOT_FOUND;
            for(UINT j=0;;j++){
                ComPtr<IDXGIOutput> output;
                if(FAILED(a->EnumOutputs(j,&output))) break;
                DXGI_OUTPUT_DESC desc;
                if(FAILED(output->GetDesc(&desc))||!desc.AttachedToDesktop)continue;
                RECT r=desc.DesktopCoordinates;
                if(x-12<r.left||b+32>=r.right||y<r.top||y>=r.bottom)continue;
                if(desc.Rotation!=DXGI_MODE_ROTATION_IDENTITY)return DXGI_ERROR_UNSUPPORTED;
                ComPtr<IDXGIOutput1> o;
                if(FAILED(h=output.As(&o)))return h;
                if(FAILED(h=D3D11CreateDevice(a.Get(),D3D_DRIVER_TYPE_UNKNOWN,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,nullptr,0,D3D11_SDK_VERSION,&device,nullptr,&ctx)))return h;
                if(FAILED(h=o->DuplicateOutput(device.Get(),&dupe)))return h;
                UINT lx=x-r.left, bx=b-r.left, sy=y-r.top;
                logo={lx-12,sy,0,lx+12,sy+1,1};
                bg={bx-32,sy,0,bx+32,sy+1,1};
                D3D11_TEXTURE2D_DESC d={88,1,1,1,DXGI_FORMAT_B8G8R8A8_UNORM,{1,0},D3D11_USAGE_STAGING,0,D3D11_CPU_ACCESS_READ,0};
                return device->CreateTexture2D(&d,nullptr,&stage);
            }
        }
    }
    HRESULT next(long long* qp,int *v){
        DXGI_OUTDUPL_FRAME_INFO f;
        ComPtr<IDXGIResource> res;
        HRESULT h=dupe->AcquireNextFrame(32,&f,&res);
        if(h==DXGI_ERROR_WAIT_TIMEOUT)return 1;
        if(FAILED(h))return h;
        struct Release{IDXGIOutputDuplication* d; ~Release(){d->ReleaseFrame();}} release{dupe.Get()};
        if(!f.LastPresentTime.QuadPart)return 1;
        ComPtr<ID3D11Texture2D> texture;
        if(FAILED(h=res.As(&texture)))return h;
        ctx->CopySubresourceRegion(stage.Get(),0,0,0,0,texture.Get(),0,&logo);
        ctx->CopySubresourceRegion(stage.Get(),0,24,0,0,texture.Get(),0,&bg);
        D3D11_MAPPED_SUBRESOURCE row;
        if(FAILED(h=ctx->Map(stage.Get(),0,D3D11_MAP_READ,0,&row)))return h;
        BYTE* data=(BYTE*)row.pData;
        *qp=f.LastPresentTime.QuadPart;
        v[0]=v[2]=255;v[1]=v[3]=v[4]=0;
        for(int i=0;i<88;i++){
            int ch=data[i*4+2],k=i<24?0:2;
            v[k]=std::min(v[k],ch);v[k+1]=std::max(v[k+1],ch);
            if(i>=24)v[4]+=ch;
        }
        v[4]/=64;v[5]=f.AccumulatedFrames;
        ctx->Unmap(stage.Get(),0);
        return 0;
    }
};
extern "C" __declspec(dllexport) HRESULT BeginProbe(int x,int y,int b,Probe **p){
    auto t=new Probe;
    HRESULT hr=t->init(x,y,b);
    if(FAILED(hr)){delete t;return hr;}
    *p=t;return hr;
}
extern "C" __declspec(dllexport) HRESULT FrameProbe(Probe* p,long long* q,int* v){return p->next(q,v);}
extern "C" __declspec(dllexport) void EndProbe(Probe *p){delete p;}
