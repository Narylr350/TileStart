using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Windows.Threading;

namespace TileStart.Host.Shell;

public sealed class OpenRequestServer
{
    private const string DefaultPipeName = "TileStart.Host";
    private readonly Action<HostRequest> _handleRequest;
    private readonly Dispatcher _dispatcher;
    private readonly string _pipeName;
    private volatile bool _stopping;
    private readonly object _threadLock = new();
    private SafeWaitHandle? _readerThread;
    private Task? _listenTask;

    public OpenRequestServer(Action<HostRequest> handleRequest, Dispatcher dispatcher)
        : this(handleRequest, dispatcher, DefaultPipeName)
    {
    }

    internal OpenRequestServer(Action<HostRequest> handleRequest, Dispatcher dispatcher, string pipeName)
    {
        _handleRequest = handleRequest;
        _dispatcher = dispatcher;
        _pipeName = pipeName;
    }

    public void Start()
    {
        // Shell 的回执期限只有 75 ms。接收与回执使用同一个阻塞线程，
        // 不等待 WPF Dispatcher，也不把第二次点击排在后台目录扫描之后。
        _listenTask = Task.Factory.StartNew(Listen, CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public async Task StopAsync()
    {
        _stopping = true;
        if (_listenTask is not { } listener) return;
        while (!listener.IsCompleted)
        {
            lock (_threadLock)
            {
                if (_readerThread is not null) CancelSynchronousIo(_readerThread);
            }
            // 若取消恰好落在“检查停止”与进入阻塞调用之间，下一轮再唤醒。
            await Task.WhenAny(listener, Task.Delay(20)).ConfigureAwait(false);
        }
        await listener.ConfigureAwait(false);
    }

    private void Listen()
    {
        const uint threadTerminate = 1; // CancelSynchronousIo 要求的线程句柄访问权。
        using var thread = OpenThread(threadTerminate, false, GetCurrentThreadId());
        if (thread.IsInvalid) throw new Win32Exception();
        lock (_threadLock) _readerThread = thread;
        try
        {
            while (!_stopping)
            {
                using var pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Message, PipeOptions.None, 4096, 1);
                try
                {
                    pipe.WaitForConnection();
                    using var message = new MemoryStream();
                    var buffer = new byte[4096];
                    do
                    {
                        if (_stopping) return;
                        var count = pipe.Read(buffer, 0, buffer.Length);
                        if (count == 0) break;
                        message.Write(buffer, 0, count);
                    } while (!pipe.IsMessageComplete);

                    var accepted = HostRequest.TryDecode(message.ToArray(), out var request);
                    if (accepted) _ = _dispatcher.BeginInvoke(() => _handleRequest(request));
                    pipe.WriteByte(accepted ? (byte)1 : (byte)0);
                }
                catch (IOException) { /* 客户端断开或退出时取消了阻塞读取。 */ }
                catch (OperationCanceledException) when (_stopping) { return; }
            }
        }
        finally { lock (_threadLock) _readerThread = null; }
    }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeWaitHandle OpenThread(uint access, bool inherit, uint threadId);
    [DllImport("kernel32.dll")]
    private static extern bool CancelSynchronousIo(SafeWaitHandle thread);
}
