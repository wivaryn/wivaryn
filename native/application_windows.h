#pragma once
#include "common.h"
#include <windows.h>
#include <wrl.h>
#include <WebView2.h>
#include <functional>
#include <map>
#include <memory>
#include <vector>

struct AppResource {
    std::wstring content_type;
    std::vector<unsigned char> bytes;
};

struct LocalApp : std::enable_shared_from_this<LocalApp> {
    std::wstring origin;
    std::wstring script;
    std::map<std::wstring, AppResource> resources;
    Microsoft::WRL::ComPtr<ICoreWebView2Environment> environment;
    std::function<void(int, const std::string&)> emit;
    unsigned long long epoch = 0;
    bool authorized = false;
    bool installed = false;

    bool contains(const std::wstring& uri) const;
    HRESULT install(ICoreWebView2* view);
    bool receive(ICoreWebView2WebMessageReceivedEventArgs* args, const std::wstring& message);
    void invalidate();
};
