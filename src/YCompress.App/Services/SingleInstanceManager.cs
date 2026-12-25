using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace YCompress.Services;

public sealed class SingleInstanceManager : IDisposable
{
    private const string MutexName = @"Local\YCompress.SingleInstance.Mutex";
    private const string PipeName = "YCompress.SingleInstance.Pipe";

    private Mutex? _mutex;
    private CancellationTokenSource? _serverCts;

    public bool TryAcquire()
    {
        _mutex = new Mutex(true, MutexName, out bool createdNew);
        if (createdNew) return true;
        _mutex.Dispose();
        _mutex = null;
        return false;
    }

    public void StartServer(Func<string[], Task> handler, CancellationToken cancellationToken)
    {
        _serverCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _serverCts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);

                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var json = await reader.ReadToEndAsync(token).ConfigureAwait(false);
                    var args = string.IsNullOrWhiteSpace(json)
                        ? Array.Empty<string>()
                        : JsonSerializer.Deserialize<string[]>(json) ?? Array.Empty<string>();

                    await handler(args).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Warn("单实例管道异常：" + ex.Message);
                    try { await Task.Delay(200, token).ConfigureAwait(false); }
                    catch { break; }
                }
            }
        }, token);
    }

    public static async Task<bool> SendToExistingAsync(string[] args, int timeoutMs = 2000)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                await using var client = new NamedPipeClientStream(
                    ".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
                await client.ConnectAsync(Math.Max(300, timeoutMs / 3)).ConfigureAwait(false);

                await using var writer = new StreamWriter(client, new UTF8Encoding(false));
                await writer.WriteAsync(JsonSerializer.Serialize(args)).ConfigureAwait(false);
                await writer.FlushAsync().ConfigureAwait(false);
                return true;
            }
            catch
            {
                await Task.Delay(250).ConfigureAwait(false);
            }
        }
        return false;
    }

    public void Dispose()
    {
        try { _serverCts?.Cancel(); } catch { }
        _serverCts?.Dispose();
        if (_mutex != null)
        {
            try { _mutex.ReleaseMutex(); } catch { }
            _mutex.Dispose();
            _mutex = null;
        }
    }
}
