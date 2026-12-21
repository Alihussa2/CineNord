using System.Data.Common;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace CineNord.WebSockets.Services;

// Haandterer een WebSocket-forbindelse med de samme to operationer som gRPC-API'et:
//   reserveSeat = ReserveSeat (et svar til afsenderen)
//   seatAction  = SeatSelection (opdateringer til alle i samme forestilling)
public class SeatingSocketHandler(
    SeatHoldService holds,
    SeatBroadcaster broadcaster,
    ILogger<SeatingSocketHandler> logger)
{
    private const int MaxMessageBytes = 4096;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task HandleAsync(WebSocket socket, CancellationToken ct)
    {
        var outgoing = Channel.CreateUnbounded<object>();
        var sending = SendMessagesAsync(socket, outgoing.Reader, ct);
        var session = new Session(outgoing.Writer);
        var closeStatus = WebSocketCloseStatus.NormalClosure;
        var closeReason = "Farvel";

        try
        {
            var buffer = new byte[MaxMessageBytes];
            while (true)
            {
                // En besked kan komme i flere dele, saa vi laeser til EndOfMessage
                var length = 0;
                ValueWebSocketReceiveResult part;
                do
                {
                    part = await socket.ReceiveAsync(buffer.AsMemory(length), ct);
                    length += part.Count;
                } while (!part.EndOfMessage && length < buffer.Length);

                if (part.MessageType == WebSocketMessageType.Close) break;
                if (part.MessageType == WebSocketMessageType.Binary)
                {
                    (closeStatus, closeReason) = (WebSocketCloseStatus.InvalidMessageType, "Kun tekst (JSON) er tilladt");
                    break;
                }
                if (!part.EndOfMessage)
                {
                    (closeStatus, closeReason) = (WebSocketCloseStatus.MessageTooBig, $"Beskeden maa hoejst fylde {MaxMessageBytes} bytes");
                    break;
                }

                await HandleMessageAsync(buffer.AsMemory(0, length), session, ct);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            // klienten forsvandt uden at lukke paent
        }
        finally
        {
            if (session.ScreeningId is { } id) broadcaster.Unsubscribe(id, outgoing.Writer);
            outgoing.Writer.TryComplete();
            await sending;
        }

        if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            try { await socket.CloseOutputAsync(closeStatus, closeReason, ct); }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException) { }
        }
    }

    // Alle fejl sendes kun til afsenderen, og forbindelsen forbliver aaben
    private async Task HandleMessageAsync(ReadOnlyMemory<byte> bytes, Session session, CancellationToken ct)
    {
        try
        {
            var message = JsonSerializer.Deserialize<ClientMessage>(bytes.Span, Json)
                ?? throw new JsonException();

            switch (message.Type)
            {
                case "reserveSeat":
                    await ReserveSeatAsync(message, session, ct);
                    break;
                case "seatAction":
                    await SeatActionAsync(message, session, ct);
                    break;
                default:
                    throw new SeatException("INVALID_ARGUMENT", "type skal vaere reserveSeat eller seatAction");
            }
        }
        catch (JsonException)
        {
            session.Outgoing.TryWrite(new ErrorResponse("INVALID_ARGUMENT", "Beskeden er ikke gyldig JSON"));
        }
        catch (SeatException ex)
        {
            session.Outgoing.TryWrite(new ErrorResponse(ex.Code, ex.Message));
        }
        catch (Exception ex) when (IsDatabaseError(ex))
        {
            logger.LogError(ex, "Databasefejl");
            session.Outgoing.TryWrite(new ErrorResponse("UNAVAILABLE", "Databasen svarer ikke, proev igen senere"));
        }
    }

    private async Task ReserveSeatAsync(ClientMessage message, Session session, CancellationToken ct)
    {
        var clientId = message.ClientId ?? "";
        await holds.ValidateClientAndScreeningAsync(message.ScreeningId, clientId, ct);
        var expiresAt = await holds.HoldAsync(message.ScreeningId, message.SeatId, clientId, ct);
        session.Outgoing.TryWrite(new ReserveSeatResponse(true, "Held", expiresAt));
    }

    private async Task SeatActionAsync(ClientMessage message, Session session, CancellationToken ct)
    {
        var clientId = message.ClientId ?? "";

        // Den foerste seatAction bestemmer, hvilken forestilling og klient forbindelsen hoerer til
        if (session.ScreeningId is null)
        {
            await holds.ValidateClientAndScreeningAsync(message.ScreeningId, clientId, ct);
            session.ScreeningId = message.ScreeningId;
            session.ClientId = clientId;
            broadcaster.Subscribe(message.ScreeningId, session.Outgoing);
        }
        else if (session.ScreeningId != message.ScreeningId || session.ClientId != clientId)
        {
            throw new SeatException("INVALID_ARGUMENT", "screeningId og clientId maa ikke aendres i samme forbindelse");
        }

        switch (message.Action)
        {
            case "select":
                await holds.HoldAsync(message.ScreeningId, message.SeatId, clientId, ct);
                break;
            case "release":
                await holds.ReleaseAsync(message.ScreeningId, message.SeatId, clientId, ct);
                break;
            default:
                throw new SeatException("INVALID_ARGUMENT", "action skal vaere select eller release");
        }
    }

    private static async Task SendMessagesAsync(WebSocket socket, ChannelReader<object> outgoing, CancellationToken ct)
    {
        try
        {
            await foreach (var message in outgoing.ReadAllAsync(ct))
            {
                // System.Text.Json escaper < og > som standard (XSS)
                var json = JsonSerializer.Serialize(message, message.GetType(), Json);
                await socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            // klienten lukkede forbindelsen
        }
    }

    private static bool IsDatabaseError(Exception? ex) =>
        ex is not null && (ex is DbException || IsDatabaseError(ex.InnerException));

    private class Session(ChannelWriter<object> outgoing)
    {
        public ChannelWriter<object> Outgoing { get; } = outgoing;
        public int? ScreeningId { get; set; }
        public string? ClientId { get; set; }
    }
}
