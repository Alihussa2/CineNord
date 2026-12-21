using System.Threading.Channels;
using CineNord.Grpc.Protos;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;

namespace CineNord.Grpc.Services;

public class SeatingGrpcService(SeatHoldService holds, SeatBroadcaster broadcaster) : SeatingService.SeatingServiceBase
{
    // Unary: et kald, et svar
    public override async Task<ReserveSeatResponse> ReserveSeat(ReserveSeatRequest request, ServerCallContext context)
    {
        await holds.ValidateClientAndScreeningAsync(request.ScreeningId, request.ClientId, context.CancellationToken);
        var expiresAt = await holds.HoldAsync(request.ScreeningId, request.SeatId, request.ClientId, context.CancellationToken);

        return new ReserveSeatResponse
        {
            Success = true,
            Status = "Held",
            ExpiresAt = Timestamp.FromDateTime(expiresAt)
        };
    }

    // Bidirectional: klienten sender valg, og alle klienter i samme forestilling faar opdateringerne.
    // Den foerste besked bestemmer, hvilken forestilling og klient streamen hoerer til.
    public override async Task SeatSelection(
        IAsyncStreamReader<SeatAction> requestStream,
        IServerStreamWriter<SeatUpdate> responseStream,
        ServerCallContext context)
    {
        var ct = context.CancellationToken;
        var updates = Channel.CreateUnbounded<SeatUpdate>();
        var sending = SendUpdatesAsync(updates.Reader, responseStream, ct);
        SeatAction? first = null;

        try
        {
            await foreach (var action in requestStream.ReadAllAsync(ct))
            {
                if (first is null)
                {
                    // Ugyldig klient eller forestilling afslutter streamen med en statuskode
                    await holds.ValidateClientAndScreeningAsync(action.ScreeningId, action.ClientId, ct);
                    first = action;
                    broadcaster.Subscribe(first.ScreeningId, updates.Writer);
                }
                else if (action.ScreeningId != first.ScreeningId || action.ClientId != first.ClientId)
                {
                    throw new RpcException(new Status(StatusCode.InvalidArgument,
                        "screening_id og client_id maa ikke aendres i samme stream"));
                }

                await HandleActionAsync(action, updates.Writer, ct);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // klienten lukkede forbindelsen
        }
        finally
        {
            if (first is not null) broadcaster.Unsubscribe(first.ScreeningId, updates.Writer);
            updates.Writer.TryComplete();
            await sending;
        }
    }

    // Fejl paa et enkelt saede sendes kun til afsenderen, og streamen fortsaetter
    private async Task HandleActionAsync(SeatAction action, ChannelWriter<SeatUpdate> sender, CancellationToken ct)
    {
        try
        {
            switch (action.Action)
            {
                case SeatActionType.Select:
                    await holds.HoldAsync(action.ScreeningId, action.SeatId, action.ClientId, ct);
                    break;
                case SeatActionType.Release:
                    await holds.ReleaseAsync(action.ScreeningId, action.SeatId, action.ClientId, ct);
                    break;
                default:
                    throw new RpcException(new Status(StatusCode.InvalidArgument, "Ukendt action"));
            }
        }
        catch (RpcException ex)
        {
            sender.TryWrite(new SeatUpdate
            {
                SeatId = action.SeatId,
                Status = "Rejected",
                ByClient = action.ClientId,
                Message = $"{ex.StatusCode}: {ex.Status.Detail}"
            });
        }
    }

    private static async Task SendUpdatesAsync(
        ChannelReader<SeatUpdate> updates, IServerStreamWriter<SeatUpdate> responseStream, CancellationToken ct)
    {
        try
        {
            await foreach (var update in updates.ReadAllAsync(ct))
                await responseStream.WriteAsync(update, ct);
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // klienten lukkede forbindelsen
        }
    }
}
