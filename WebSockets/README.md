# WebSockets - live saedevalg

De samme to operationer som i gRPC, men med JSON-beskeder og sin egen database (`ws_db`).

```
docker compose up -d                                   # fra projektets rod
dotnet run --project WebSockets/CineNord.WebSockets    # ws://localhost:5105/ws/seating
```

Tabeller og testdata oprettes automatisk: forestilling 7 (saede 1-30) og forestilling 8 (saede 31-50).

## Beskeder fra klienten
```json
{ "type": "reserveSeat", "screeningId": 7, "seatId": 1, "clientId": "anna" }
{ "type": "seatAction", "screeningId": 7, "seatId": 2, "action": "select", "clientId": "anna" }
{ "type": "seatAction", "screeningId": 7, "seatId": 2, "action": "release", "clientId": "anna" }
```
`reserveSeat` svarer til unary `ReserveSeat`. `seatAction` svarer til `SeatSelection`: den foerste `seatAction`
bestemmer forestilling og klient, og derefter faar forbindelsen alle opdateringer i forestillingen.

## Beskeder fra serveren
```json
{ "type": "reserveSeatResponse", "success": true, "status": "Held", "expiresAt": "2027-01-02T12:05:00Z" }
{ "type": "seatUpdate", "seatId": 2, "status": "Held", "byClient": "anna", "message": "" }
{ "type": "error", "code": "ALREADY_EXISTS", "message": "Saede 2 er allerede reserveret af en anden" }
```
Fejlkoderne er de samme som i gRPC: `INVALID_ARGUMENT`, `NOT_FOUND`, `ALREADY_EXISTS`, `FAILED_PRECONDITION`, `UNAVAILABLE`.
Fejl sendes kun til afsenderen, og forbindelsen forbliver aaben. Binaere beskeder lukkes med kode 1003 og beskeder over 4096 bytes med 1009.

## Sikkerhed
- **SQL-injection:** alle vaerdier sendes som SQL-parametre (EF Core).
- **XSS:** `clientId` maa kun indeholde bogstaver, tal, `_` og `-`, og JSON-svar escaper `<` og `>`.
- **CSRF (Cross-Site WebSocket Hijacking):** `Origin` skal staa i `AllowedOrigins` i `appsettings.json`, ellers svares 403. Klienter uden `Origin`, fx Postman, er tilladt.

## Test
Automatisk (serveren skal koere):
```
cd WebSockets/Tests
pip install -r requirements.txt
pytest -v
```

Postman: New -> WebSocket -> `ws://localhost:5105/ws/seating`. Aabn to faner, og send beskederne ovenfor som `anna` og `bo`.
