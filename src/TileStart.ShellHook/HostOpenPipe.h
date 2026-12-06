#pragma once
#include <windows.h>

namespace tilestart
{
    // pipe 必须是以 FILE_FLAG_OVERLAPPED 打开的本地命名管道。
    inline bool ExchangeOpen(HANDLE pipe, ULONGLONG deadline)
    {
        const HANDLE event = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (!event) return false;
        const auto transfer = [&](auto start, DWORD expected) {
            if (GetTickCount64() >= deadline) return false;
            OVERLAPPED io{};
            io.hEvent = event;
            ResetEvent(event);
            DWORD count = 0;
            if (!start(io)) {
                if (GetLastError() != ERROR_IO_PENDING) return false;
                const auto now = GetTickCount64();
                const DWORD remaining = now < deadline ? static_cast<DWORD>(deadline - now) : 0;
                if (WaitForSingleObject(event, remaining) != WAIT_OBJECT_0) {
                    // 取消只针对这次 I/O。等本地管道内核完成取消后，才能释放栈上的 OVERLAPPED 和缓冲区。
                    CancelIoEx(pipe, &io);
                    GetOverlappedResult(pipe, &io, &count, TRUE);
                    return false;
                }
            }
            return GetOverlappedResult(pipe, &io, &count, FALSE) && count == expected && GetTickCount64() < deadline;
        };

        constexpr char command[] = "OPEN";
        constexpr DWORD length = sizeof(command) - 1;
        BYTE ack = 0;
        const bool accepted = transfer([&](OVERLAPPED& io) {
            return WriteFile(pipe, command, length, nullptr, &io);
        }, length) && transfer([&](OVERLAPPED& io) {
            return ReadFile(pipe, &ack, 1, nullptr, &io);
        }, 1) && ack == 1;
        CloseHandle(event);
        return accepted;
    }
}
