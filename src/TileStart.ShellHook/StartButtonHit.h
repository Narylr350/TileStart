#pragma once
#include <windows.h>

namespace tilestart
{
    template<class RootAtPoint>
    bool HitsVisibleStart(HWND taskbar, const RECT& button, POINT point, RootAtPoint rootAtPoint)
    {
        // Win11 的输入窗口可能是 Start 的兄弟窗口；两者都必须属于当前实际命中的任务栏。
        return taskbar && PtInRect(&button, point) && rootAtPoint(point) == taskbar;
    }
}
