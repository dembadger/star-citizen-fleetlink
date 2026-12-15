using System.Runtime.CompilerServices;
using FleetLink.Telemetry;

namespace FleetLink.Forwarder;

internal static class LocalFrames
{
    public static async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadAsync([EnumeratorCancellation] CancellationToken token)
    {
        using var connection = new TelemetryConnection();
        await foreach (var frame in connection.ReadRawFramesAsync(token).ConfigureAwait(false))
            yield return frame;
    }
}
