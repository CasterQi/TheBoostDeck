using System.IO.Pipes;

namespace TheBoostDeck.App;

/// <summary>
/// Lets a second TheBoostDeck process talk to the instance that is already running:
/// it can hand over a .boostskin package path, or ask the running window to come to
/// the front instead of exiting silently.
/// </summary>
internal static class SkinImportChannel
{
    private const string PipeName = "TheBoostDeck.SkinImport";
    private const string ActivateMessage = "activate";
    private const int ConnectTimeoutMs = 2500;

    public static bool TrySend(string path) => Send(path);

    public static bool TryActivate() => Send(ActivateMessage);

    private static bool Send(string message)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            client.Connect(ConnectTimeoutMs);
            using var writer = new StreamWriter(client);
            writer.WriteLine(message);
            writer.Flush();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static void Listen(Action<string> onPath, Action onActivate, CancellationToken token)
    {
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);

                    using var reader = new StreamReader(server);
                    var line = await reader.ReadLineAsync(token).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    var message = line.Trim();
                    if (string.Equals(message, ActivateMessage, StringComparison.Ordinal))
                        onActivate();
                    else
                        onPath(message);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception)
                {
                    try
                    {
                        await Task.Delay(500, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }
        }, token);
    }
}
