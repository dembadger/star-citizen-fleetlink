using FleetLink.Forwarder;
using FleetLink.Telemetry;

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
await using var frames = TelemetryDecoder.DecodeFrames(LocalFrames.ReadAsync(deadline.Token), deadline.Token)
    .GetAsyncEnumerator(deadline.Token);
if (!await frames.MoveNextAsync()) throw new InvalidOperationException("No simulator telemetry.");
var frame = frames.Current;
if (frame.Vehicle?.State?.Shields?.Faces.Count != 4 || frame.Events?.Events.Count is not > 0 ||
    frame.Weapons?.Weapons.Count is not > 0 || frame.ForceFeedback?.Angular?.X is null || frame.Turret is null ||
    frame.Actor?.Environment?.HasAmbientRadiationRate != true || frame.Actor.Vitals?.IntoxicationLevel != 2)
    throw new InvalidOperationException("The Forwarder input did not decode the full-schema simulator fixture.");
Console.WriteLine("Forwarder input and shared decoder received the full-schema simulator fixture.");
