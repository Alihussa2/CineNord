# CineNord SOAP API – BookingService

SOAP-API til billetbooking i CineNord. Bygget med ASP.NET Core 8, SoapCore og PostgreSQL (`soap_db`).

## Start

```
docker compose up -d                 # fra roden af repoet
cd Soap/CineNord.Soap
dotnet run
```

- WSDL: http://localhost:5102/BookingService.asmx?wsdl
- Endpoint: `POST http://localhost:5102/BookingService.asmx` med `Content-Type: text/xml` og en `SOAPAction`-header
- Health: http://localhost:5102/health

Tabeller og testdata oprettes automatisk ved første start (3 forestillinger, 15 sæder hver, 2 bookinger).

## Operationer

| Operation | Type | Kan give fault |
| --- | --- | --- |
| `GetBooking(bookingId)` | Læser | BookingNotFoundFault, InvalidInputFault |
| `GetAvailableSeats(screeningId)` | Læser | InvalidInputFault |
| `CreateBooking(screeningId, seatId, customerEmail)` | Ændrer | SeatAlreadyBookedFault, InvalidInputFault |
| `CancelBooking(bookingId)` | Ændrer | BookingNotFoundFault, InvalidInputFault |

Uventede fejl (fx databasen er nede) returneres som en generel `Server`-fault uden interne detaljer.

## Eksempel

```
POST /BookingService.asmx
Content-Type: text/xml; charset=utf-8
SOAPAction: "http://cinenord.dk/booking/IBookingService/GetBooking"

<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/" xmlns:b="http://cinenord.dk/booking">
  <soap:Body>
    <b:GetBooking>
      <b:bookingId>1</b:bookingId>
    </b:GetBooking>
  </soap:Body>
</soap:Envelope>
```

## Tests

Importér `Soap/tests/CineNord.Soap.postman_collection.json` i Postman og kør hele collectionen (Run collection).
Den har 5 positive og 11 negative requests (69 assertions). De positive gemmer id'er, som de negative bruger, så kør dem i rækkefølge.

## Hvor sker hvad (til eksamen)

| Emne | Fil |
| --- | --- |
| WSDL-generering (kontrakten) | `Contracts/IBookingService.cs` + `Program.cs` (`UseSoapEndpoint`) |
| Sammensatte typer i WSDL'en | `Contracts/DataContracts.cs` |
| De 3 faults | `Faults/FaultContracts.cs` og `[FaultContract]` i `IBookingService.cs` |
| Sikkerhed via faults (ingen stack traces) | `Services/BookingService.cs` → `Execute()` |
| SQL-injection | `Services/BookingService.cs` (kun EF Core/LINQ, parametriseret) |
| XSS | `Services/BookingService.cs` → `ValidateEmail()` + CSP-header i `Program.cs` |
| CSRF | Kommentar i `Program.cs` (ingen cookies, SOAPAction-header kræver preflight) |
| Dobbeltbooking forhindres i databasen | `Data/SoapDbContext.cs` (partial unique index) |
