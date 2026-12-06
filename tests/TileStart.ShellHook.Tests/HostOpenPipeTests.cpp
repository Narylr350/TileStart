#include "../../src/TileStart.ShellHook/HostOpenPipe.h"
#include "../../src/TileStart.ShellHook/StartButtonHit.h"
#include <chrono>
#include <cstdio>
#include <cstring>
#include <string>
#include <thread>

// 每个用例只连接本进程创建的管道；不装 Hook、不访问生产管道，也不启动桌面程序。
bool RunCase(const wchar_t* label, int reply, bool hold, bool expected)
{
    const auto name = std::wstring(L"\\\\.\\pipe\\TileStart-IPC-Test-") + std::to_wstring(GetCurrentProcessId()) + label;
    const auto server = CreateNamedPipeW(name.c_str(), PIPE_ACCESS_DUPLEX | FILE_FLAG_FIRST_PIPE_INSTANCE,
        PIPE_TYPE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS, 1, 128, 128, 0, nullptr);
    if (server == INVALID_HANDLE_VALUE) return false;
    const auto client = CreateFileW(name.c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr,
        OPEN_EXISTING, FILE_FLAG_OVERLAPPED, nullptr);
    if (client == INVALID_HANDLE_VALUE) { CloseHandle(server); return false; }

    bool receivedOpen = false;
    const auto done = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!done) { CloseHandle(client); CloseHandle(server); return false; }
    std::thread peer([&] {
        char command[4]{}; DWORD received = 0;
        receivedOpen = ReadFile(server, command, sizeof(command), &received, nullptr)
            && received == 4 && std::memcmp(command, "OPEN", 4) == 0;
        // 只有客户端返回才发迟到的 ACK；1.5 秒上限让旧同步实现也能结束测试。
        if (hold) WaitForSingleObject(done, 1500);
        if (receivedOpen && reply >= 0) {
            const auto value = static_cast<BYTE>(reply); DWORD sent;
            WriteFile(server, &value, 1, &sent, nullptr);
        }
        CloseHandle(server);
    });
    const auto start = std::chrono::steady_clock::now();
    const bool accepted = tilestart::ExchangeOpen(client, GetTickCount64() + (hold ? 75 : 1000));
    const auto ms = std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now() - start).count();
    SetEvent(done); CloseHandle(client); peer.join(); CloseHandle(done);
    const bool ok = receivedOpen && accepted == expected && (!hold || ms < 800);
    std::wprintf(L"%ls %ls (accepted=%d, elapsed=%lldms)\n", ok ? L"PASS" : L"FAIL", label, accepted, ms);
    return ok;
}

int main()
{
    // 仅用不可见的测试窗口提供真实父子关系和坐标，不操作 Explorer 或桌面输入。
    const HWND tray = CreateWindowExW(0, L"STATIC", nullptr, WS_POPUP, 0, 0, 128, 64,
                                      nullptr, nullptr, nullptr, nullptr);
    const HWND anchor = tray ? CreateWindowExW(0, L"STATIC", nullptr, WS_CHILD, 8, 4, 32, 32,
                                              tray, nullptr, nullptr, nullptr) : nullptr;
    RECT r{};
    bool hitOk = anchor && !IsWindowVisible(anchor) && GetWindowRect(anchor, &r);
    const POINT inside{r.left + 1, r.top + 1};
    hitOk = hitOk && tilestart::HitsVisibleStart(anchor, inside, [=](POINT) { return tray; })
        && !tilestart::HitsVisibleStart(anchor, inside, [=](POINT) { return anchor; })
        && !tilestart::HitsVisibleStart(anchor, inside, [](POINT) -> HWND { return nullptr; })
        && !tilestart::HitsVisibleStart(anchor, POINT{r.right, r.top}, [=](POINT) { return tray; });
    if (tray) DestroyWindow(tray);
    std::wprintf(L"%ls start-hit (visible, covered, unknown, outside)\n", hitOk ? L"PASS" : L"FAIL");
    bool ok = RunCase(L"accept", 1, false, true) && hitOk;
    ok = RunCase(L"reject", 0, false, false) && ok;
    ok = RunCase(L"disconnect", -1, false, false) && ok;
    ok = RunCase(L"silent-peer", 1, true, false) && ok;
    return ok ? 0 : 1;
}
