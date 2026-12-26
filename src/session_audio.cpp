#include <windows.h>
#include <mmdeviceapi.h>
#include <audiopolicy.h>
#include <wrl/client.h>
using Microsoft::WRL::ComPtr;

// Called on the WinForms STA. Keep only a session we muted ourselves.
extern "C" __declspec(dllexport) ISimpleAudioVolume* quietSession(DWORD pid) {
    ComPtr<IMMDeviceEnumerator> devices;
    ComPtr<IMMDevice> device;
    ComPtr<IAudioSessionManager2> manager;
    ComPtr<IAudioSessionEnumerator> sessions;
    int count = 0;
    if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&devices))) ||
        FAILED(devices->GetDefaultAudioEndpoint(eRender, eMultimedia, &device)) ||
        FAILED(device->Activate(__uuidof(IAudioSessionManager2), CLSCTX_ALL, nullptr, reinterpret_cast<void**>(manager.GetAddressOf()))) ||
        FAILED(manager->GetSessionEnumerator(&sessions)) || FAILED(sessions->GetCount(&count))) return nullptr;
    for (int i=0; i<count; ++i) {
        ComPtr<IAudioSessionControl> session;
        ComPtr<IAudioSessionControl2> control;
        ComPtr<ISimpleAudioVolume> audio;
        DWORD owner=0;
        BOOL muted=FALSE;
        if (SUCCEEDED(sessions->GetSession(i,&session)) && SUCCEEDED(session.As(&control)) &&
            control->GetProcessId(&owner)==S_OK && owner==pid && SUCCEEDED(session.As(&audio)) &&
            SUCCEEDED(audio->GetMute(&muted)) && !muted && SUCCEEDED(audio->SetMute(TRUE,nullptr)))
            return audio.Detach();
    }
    return nullptr;
}
extern "C" __declspec(dllexport) void restoreSession(ISimpleAudioVolume* audio) {
    if (audio) { audio->SetMute(FALSE,nullptr); audio->Release(); }
}
