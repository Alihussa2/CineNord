using System.Collections.Concurrent;
using System.Threading.Channels;
using CineNord.Grpc.Protos;

namespace CineNord.Grpc.Services;

// Holder styr paa, hvilke klienter der foelger hvilken forestilling, og sender opdateringer til dem alle.
// Hver klient har sin egen kanal, fordi man ikke maa skrive til en gRPC-stream fra flere traade samtidig.
public class SeatBroadcaster
{
    private readonly ConcurrentDictionary<int, ConcurrentDictionary<ChannelWriter<SeatUpdate>, byte>> _screenings = new();

    public void Subscribe(int screeningId, ChannelWriter<SeatUpdate> client) =>
        _screenings.GetOrAdd(screeningId, _ => new()).TryAdd(client, 0);

    public void Unsubscribe(int screeningId, ChannelWriter<SeatUpdate> client)
    {
        if (_screenings.TryGetValue(screeningId, out var clients))
            clients.TryRemove(client, out _);
    }

    public void Publish(int screeningId, SeatUpdate update)
    {
        if (!_screenings.TryGetValue(screeningId, out var clients)) return;
        foreach (var client in clients.Keys)
            client.TryWrite(update);
    }
}
