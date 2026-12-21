namespace CineNord.WebSockets.Services;

// Besked fra klienten. Type er "reserveSeat" eller "seatAction"; Action er "select" eller "release"
public record ClientMessage(string? Type, int ScreeningId, int SeatId, string? ClientId, string? Action);

// Beskeder fra serveren (samme felter som i seating.proto)
public record ReserveSeatResponse(bool Success, string Status, DateTime ExpiresAt)
{
    public string Type => "reserveSeatResponse";
}

public record SeatUpdate(int SeatId, string Status, string ByClient, string Message = "")
{
    public string Type => "seatUpdate";
}

public record ErrorResponse(string Code, string Message)
{
    public string Type => "error";
}

// Koderne har samme navne som statuskoderne i gRPC
public class SeatException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
