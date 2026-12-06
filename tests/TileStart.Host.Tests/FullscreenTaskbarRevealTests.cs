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
        var run = FullscreenTaskbarReveal.RunAsync(hits.Dequeue, _ => moves++, _ => pending.Task);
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
            _ => moves++, _ => Task.CompletedTask));
        Assert.Equal(4, moves);
    }

    [Fact]
    public async Task StopsIfMenuClosesOrAnotherWindowOwnsPoint()
    {
        foreach (var stop in new[] { TaskbarHit.Inactive, TaskbarHit.OtherWindow, TaskbarHit.NoButton })
        {
            var hits = new Queue<TaskbarHit>([TaskbarHit.Covered, stop]);
            var moves = 0;
            Assert.Equal(stop, await FullscreenTaskbarReveal.RunAsync(hits.Dequeue, _ => moves++, _ => Task.CompletedTask));
            Assert.Equal(1, moves);
        }
    }
    [Fact]
    public async Task AlreadyTopmostTaskbarIsReorderedInsteadOfSkippingTheHitCheck()
    {
        foreach (var appTopmost in new[] { false, true })
        {
            var covered = FullscreenTaskbarReveal.CoveredHit(appTopmost, true);
            var calls = new List<TaskbarHit>();
            var result = await FullscreenTaskbarReveal.RunAsync(
                () => calls.Count == 0 ? covered : TaskbarHit.Taskbar, calls.Add, _ => Task.CompletedTask);
            Assert.Equal(TaskbarHit.Taskbar, result);
            Assert.Equal(TaskbarHit.CoveredTopmostTray, Assert.Single(calls));
        }
    }

    [Fact]
    public async Task NeverPromotesOrdinaryTrayButRechecksWhenExplorerChangesItsBand()
    {
        var waiting = FullscreenTaskbarReveal.CoveredHit(true, false);
        Assert.Equal(TaskbarHit.WaitingForShell, waiting);
        var hits = new Queue<TaskbarHit>([waiting, waiting, TaskbarHit.CoveredTopmostTray, TaskbarHit.Taskbar, TaskbarHit.Taskbar]);
        var calls = new List<TaskbarHit>();
        Assert.Equal(TaskbarHit.Taskbar, await FullscreenTaskbarReveal.RunAsync(hits.Dequeue, calls.Add, _ => Task.CompletedTask));
        Assert.Equal(TaskbarHit.CoveredTopmostTray, Assert.Single(calls));
        Assert.Equal(waiting, await FullscreenTaskbarReveal.RunAsync(() => waiting, _ => throw new InvalidOperationException(), _ => Task.CompletedTask));
    }
}
