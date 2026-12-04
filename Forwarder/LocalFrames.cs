using System.Runtime.CompilerServices;
using Grpc.Core;
using Grpc.Net.Client;

namespace FleetLink.Forwarder;

internal static class LocalFrames
{
    private static readonly Marshaller<byte[]> Raw = Marshallers.Create<byte[]>(bytes => bytes, bytes => bytes);
    private static readonly Method<byte[], byte[]> TelemetryStream = new(MethodType.ServerStreaming,
        "sc.game.telemetry.v1.GameTelemetryService", "TelemetryStream", Raw, Raw);

    public static async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadAsync([EnumeratorCancellation] CancellationToken token)
    {
        using var channel = GrpcChannel.ForAddress("http://127.0.0.1:2942");
        var invoker = channel.CreateCallInvoker();
        while (!token.IsCancellationRequested)
        {
            using var call = invoker.AsyncServerStreamingCall(TelemetryStream, null,
                new CallOptions(cancellationToken: token), Array.Empty<byte>());
            while (await NextAsync(call.ResponseStream, token).ConfigureAwait(false))
                yield return call.ResponseStream.Current;
            await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
        }
    }

    private static async Task<bool> NextAsync(IAsyncStreamReader<byte[]> stream, CancellationToken token)
    {
        try { return await stream.MoveNext(token).ConfigureAwait(false); }
        catch (RpcException) when (!token.IsCancellationRequested) { return false; }
    }
}
