using TileStart.Host.Shell;

namespace TileStart.Host.Tests;

public sealed class FullscreenTaskbarRevealTests
{
    [Fact]
    public async Task RequestsBeforeYieldAndChecksAgainAfterExplorerReorders()
    {
        var hits = new Queue<TaskbarHit>([TaskbarHit.Covered, TaskbarHit.Taskbar, TaskbarHit.Covered,
            TaskbarHit.Taskbar, TaskbarHit.Taskbar]);
        var pending = new TaskCompletionSource();
        var moves = 0;
        var run = FullscreenTaskbarReveal.RunAsync(hits.Dequeue, () => moves++, _ => pending.Task);
        Assert.Equal(1, moves);
        Assert.False(run.IsCompleted);
        pending.SetResult();
        Assert.Equal(TaskbarHit.Taskbar, await run);
        Assert.Equal(2, moves);
    }

    [Fact]
    public async Task AcceptedRequestAloneDoesNotPass()
    {
        var moves = 0;
        Assert.Equal(TaskbarHit.Covered, await FullscreenTaskbarReveal.RunAsync(() => TaskbarHit.Covered,
            () => moves++, _ => Task.CompletedTask));
        Assert.Equal(4, moves);
    }

    [Fact]
    public async Task StopsIfMenuClosesOrAnotherWindowOwnsPoint()
    {
        foreach (var stop in new[] { TaskbarHit.Inactive, TaskbarHit.OtherWindow, TaskbarHit.TopmostBand, TaskbarHit.NoButton })
        {
            var hits = new Queue<TaskbarHit>([TaskbarHit.Covered, stop]);
            var moves = 0;
            Assert.Equal(stop, await FullscreenTaskbarReveal.RunAsync(hits.Dequeue, () => moves++, _ => Task.CompletedTask));
            Assert.Equal(1, moves);
        }
    }
}
