#pragma once
#include <windows.h>
#include <cwchar>
#include <cstdint>
#include <string>

// 独立的短命窗口管理模式，不加载 ShellHook。Host 正常收起时关闭 stdin；
// 即便 Host 崩溃，写端也会由系统关闭，本进程仍可恢复自己抬起的任务栏。
namespace fullscreen_taskbar {
inline HWND WindowArg(const wchar_t* text) {
    wchar_t* end{};
    auto value = std::wcstoull(text, &end, 16);
    return text != end && *end == 0 ? reinterpret_cast<HWND>(value) : nullptr;
}
inline DWORD Pid(HWND w) { DWORD pid{}; GetWindowThreadProcessId(w, &pid); return pid; }
inline bool Topmost(HWND w) { return (GetWindowLongPtrW(w, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0; }
inline int Run(const wchar_t* menu_arg, const wchar_t* app_arg, const wchar_t* tray_arg) {
    const auto menu = WindowArg(menu_arg), app = WindowArg(app_arg), tray = WindowArg(tray_arg);
    const auto input = GetStdHandle(STD_INPUT_HANDLE);
    auto requested = [&] { DWORD available{}; return PeekNamedPipe(input,nullptr,0,nullptr,&available,nullptr) != FALSE; };
    if (!menu || !app || !tray || !requested() || GetFileType(input) != FILE_TYPE_PIPE) return 2;
    SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    const auto explorer = Pid(GetShellWindow()), host = Pid(menu);
    wchar_t cls[64]{};
    if (!host || !explorer || Pid(tray) != explorer || !GetClassNameW(tray,cls,64) ||
        (wcscmp(cls,L"Shell_TrayWnd") && wcscmp(cls,L"Shell_SecondaryTrayWnd"))) return 2;
    const auto monitor = MonitorFromWindow(menu, MONITOR_DEFAULTTONULL);
    if (!monitor || MonitorFromWindow(tray,0) != monitor || MonitorFromWindow(app,0) != monitor) return 2;
    const auto button = FindWindowExW(tray,nullptr,L"Start",nullptr);
    RECT r{}, bar{};
    if (!button || !GetWindowRect(button,&r) || IsRectEmpty(&r) || !GetWindowRect(tray,&bar)) return 2;
    POINT pt{r.left+(r.right-r.left)/2,r.top+(r.bottom-r.top)/2};
    if (!PtInRect(&bar,pt) || GetAncestor(WindowFromPoint(pt),GA_ROOT) != app ||
        !IsWindowVisible(menu) || GetForegroundWindow() != menu || !Topmost(app) || Topmost(tray)) return 0;
    constexpr auto marker = L"TileStart.TemporaryTaskbarOrder";
    const auto token = reinterpret_cast<HANDLE>(static_cast<uintptr_t>(GetCurrentProcessId()));
    if (GetPropW(tray,marker) || !SetPropW(tray,marker,token)) return 1;
    constexpr UINT flags = SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE | SWP_NOOWNERZORDER;
    // 只有初始为非置顶且仍被这个全屏窗口挡住时才提升；不改变游戏窗口。
    const bool raised = requested() && GetForegroundWindow()==menu && !Topmost(tray) &&
        GetAncestor(WindowFromPoint(pt),GA_ROOT)==app && SetWindowPos(tray,HWND_TOPMOST,0,0,0,0,flags);
    if (raised) {
        while (requested() && GetPropW(tray,marker)==token && Pid(menu)==host && IsWindowVisible(menu)) {
            const auto fg = GetForegroundWindow();
            if (Pid(fg)!=host && GetAncestor(fg,GA_ROOT)!=tray) break;
            Sleep(32);
        }
    }
    // Explorer 重建窗口时旧属性随 HWND 消失，不把新的任务栏误降级。
    if (Pid(tray)==explorer && GetPropW(tray,marker)==token) {
        if (raised && Topmost(tray)) SetWindowPos(tray,HWND_NOTOPMOST,0,0,0,0,flags);
        RemovePropW(tray,marker);
    }
    return raised ? 0 : 1;
}
}
