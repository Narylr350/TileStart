namespace TileStart.Host.Shell;

internal enum TaskbarHit { Covered, Taskbar, OtherWindow, TopmostBand, NoButton, Inactive }

internal static class FullscreenTaskbarReveal
{
    internal static async Task<TaskbarHit> RunAsync(Func<TaskbarHit> inspect, Action reorder, Func<int, Task> delay)
    {
        // Explorer 可能在菜单激活之后再次重排。先同步检查，再短暂复查；
        // SetWindowPos 接受异步请求不等于按钮已经可点，最后一次只读回结果。
        foreach (var pause in new[] { 40, 80, 140, 240 })
        {
            var hit = inspect();
            if (hit == TaskbarHit.Covered) reorder();
            else if (hit != TaskbarHit.Taskbar) return hit;
            await delay(pause);
        }
        return inspect();
    }
}
