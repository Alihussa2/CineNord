using System.Text.RegularExpressions;
using CineNord.Grpc.Data;
using CineNord.Grpc.Protos;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;

namespace CineNord.Grpc.Services;

// Forretningslogikken: reserver og frigiv saeder i databasen, og fortael det til alle i forestillingen.
// Fejl kastes som RpcException med den rigtige gRPC-statuskode.
public partial class SeatHoldService(
    IDbContextFactory<GrpcDbContext> dbFactory,
    SeatBroadcaster broadcaster,
    IConfiguration config)
{
    private readonly TimeSpan _holdTime = TimeSpan.FromSeconds(config.GetValue("SeatHold:Seconds", 300));

    // Sikrer at opdateringer sendes ud i samme raekkefoelge, som de sker i databasen
    private readonly SemaphoreSlim _lock = new(1, 1);

    // Kun bogstaver, tal, _ og - : client_id sendes videre til andre klienter, saa HTML maa ikke slippe igennem (XSS)
    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,50}\z")]
    private static partial Regex ClientIdPattern();

    public async Task ValidateClientAndScreeningAsync(int screeningId, string clientId, CancellationToken ct)
    {
        if (screeningId <= 0)
            throw Error(StatusCode.InvalidArgument, "screening_id skal vaere stoerre end 0");
        if (!ClientIdPattern().IsMatch(clientId))
            throw Error(StatusCode.InvalidArgument, "client_id skal vaere 1-50 tegn: bogstaver, tal, _ eller -");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (!await db.Screenings.AnyAsync(s => s.Id == screeningId, ct))
            throw Error(StatusCode.NotFound, $"Forestilling {screeningId} findes ikke");
    }

    public async Task<DateTime> HoldAsync(int screeningId, int seatId, string clientId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await ValidateSeatAsync(db, screeningId, seatId, ct);

        await _lock.WaitAsync(ct);
        try
        {
            var now = DateTime.UtcNow;
            var expiresAt = now.Add(_holdTime);

            // Een atomar SQL-saetning, saa to klienter aldrig kan faa det samme saede.
            // Et optaget saede overtages kun, hvis reservationen er udloebet eller er klientens egen (forlaenges).
            // Vaerdierne i {} bliver til SQL-parametre, saa SQL-injection er ikke mulig.
            var rows = await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "SeatHolds" ("ScreeningId", "SeatId", "ClientId", "ExpiresAt")
                VALUES ({screeningId}, {seatId}, {clientId}, {expiresAt})
                ON CONFLICT ("ScreeningId", "SeatId") DO UPDATE
                SET "ClientId" = EXCLUDED."ClientId", "ExpiresAt" = EXCLUDED."ExpiresAt"
                WHERE "SeatHolds"."ExpiresAt" <= {now} OR "SeatHolds"."ClientId" = {clientId}
                """, ct);

            if (rows == 0)
                throw Error(StatusCode.AlreadyExists, $"Saede {seatId} er allerede reserveret af en anden");

            broadcaster.Publish(screeningId, new SeatUpdate { SeatId = seatId, Status = "Held", ByClient = clientId });
            return expiresAt;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ReleaseAsync(int screeningId, int seatId, string clientId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await ValidateSeatAsync(db, screeningId, seatId, ct);

        await _lock.WaitAsync(ct);
        try
        {
            var rows = await db.SeatHolds
                .Where(h => h.ScreeningId == screeningId && h.SeatId == seatId && h.ClientId == clientId)
                .ExecuteDeleteAsync(ct);

            if (rows == 0)
                throw Error(StatusCode.FailedPrecondition, $"Du har ikke reserveret saede {seatId}");

            broadcaster.Publish(screeningId, new SeatUpdate { SeatId = seatId, Status = "Released", ByClient = clientId });
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ReleaseExpiredAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        await _lock.WaitAsync(ct);
        try
        {
            var expired = await db.SeatHolds
                .FromSql($"""DELETE FROM "SeatHolds" WHERE "ExpiresAt" <= {DateTime.UtcNow} RETURNING *""")
                .AsNoTracking()
                .ToListAsync(ct);

            foreach (var hold in expired)
                broadcaster.Publish(hold.ScreeningId, new SeatUpdate
                {
                    SeatId = hold.SeatId,
                    Status = "Released",
                    ByClient = hold.ClientId,
                    Message = "Reservationen er udloebet"
                });
        }
        finally
        {
            _lock.Release();
        }
    }

    private static async Task ValidateSeatAsync(GrpcDbContext db, int screeningId, int seatId, CancellationToken ct)
    {
        if (seatId <= 0)
            throw Error(StatusCode.InvalidArgument, "seat_id skal vaere stoerre end 0");

        // Saedet skal ligge i den sal, forestillingen vises i
        var exists = await db.Screenings
            .Where(s => s.Id == screeningId)
            .AnyAsync(s => db.Seats.Any(seat => seat.Id == seatId && seat.HallNumber == s.HallNumber), ct);
        if (!exists)
            throw Error(StatusCode.NotFound, $"Saede {seatId} findes ikke i forestilling {screeningId}");
    }

    private static RpcException Error(StatusCode code, string message) => new(new Status(code, message));
}
