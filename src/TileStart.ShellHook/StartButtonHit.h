#pragma once
#include <windows.h>

namespace tilestart
{
    template<class RootAtPoint>
    bool HitsVisibleStart(HWND startButton, POINT point, RootAtPoint rootAtPoint)
    {
        // Win11 可以隐藏 Start 定位窗口，让任务栏自身接收点击；可见性由点击位置实际命中的根窗口决定。
        const HWND taskbar = GetParent(startButton);
        RECT button{};
        return taskbar && GetWindowRect(startButton, &button) && PtInRect(&button, point) && rootAtPoint(point) == taskbar;
    }
}
