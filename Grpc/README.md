# gRPC - live saedevalg

```
docker compose up -d                         # fra projektets rod
dotnet run --project Grpc/CineNord.Grpc      # localhost:5104
```

Tabeller og testdata oprettes automatisk: forestilling 7 (saede 1-30) og forestilling 8 (saede 31-50).
C#-koden genereres fra `Protos/seating.proto` af `Grpc.Tools`, hver gang projektet bygges (se `obj/`).

## Operationer
| RPC | Type | Hvad sker der |
|---|---|---|
| `ReserveSeat` | Unary | Reserverer et saede i 5 minutter |
| `SeatSelection` | Bidirectional | Klienten sender select/release. Alle klienter i samme forestilling faar opdateringen |

Den foerste besked i en `SeatSelection`-stream bestemmer forestilling og klient.

## Statuskoder
| Kode | Hvornaar |
|---|---|
| `INVALID_ARGUMENT` | Ugyldigt id eller client_id, eller streamen skifter klient/forestilling |
| `NOT_FOUND` | Forestilling eller saede findes ikke |
| `ALREADY_EXISTS` | Saedet er reserveret af en anden |
| `FAILED_PRECONDITION` | Man frigiver et saede, man ikke har |
| `UNAVAILABLE` | Databasen svarer ikke |

I `SeatSelection` afslutter en ugyldig klient/forestilling streamen med koden. Fejl paa et enkelt saede sendes
kun til afsenderen som `status: "Rejected"` med koden i `message`, og streamen fortsaetter.

## Sikkerhed
- **SQL-injection:** alle vaerdier sendes som SQL-parametre (EF Core).
- **XSS:** `client_id` vises for andre klienter og maa derfor kun indeholde bogstaver, tal, `_` og `-`.
- **CSRF:** API'et bruger ingen cookies, og en browser kan ikke sende `application/grpc` fra en fremmed side uden CORS-tilladelse.

## Test
Automatisk (serveren skal koere):
```
cd Grpc/Tests
pip install -r requirements.txt
pytest -v
```

Postman: New -> gRPC -> `localhost:5104` -> Use server reflection.

`ReserveSeat`:
```json
{ "screening_id": 7, "seat_id": 1, "client_id": "anna" }
```
Skift til `"client_id": "bo"` for `ALREADY_EXISTS`, `"seat_id": 0` for `INVALID_ARGUMENT` og `"screening_id": 999` for `NOT_FOUND`.

`SeatSelection`: aabn to faner, og send fra hver sin klient. Begge faner faar beskederne, efter de har sendt den foerste.
```json
{ "screening_id": 7, "seat_id": 2, "action": "SEAT_ACTION_TYPE_SELECT", "client_id": "anna" }
{ "screening_id": 7, "seat_id": 3, "action": "SEAT_ACTION_TYPE_SELECT", "client_id": "bo" }
{ "screening_id": 7, "seat_id": 2, "action": "SEAT_ACTION_TYPE_RELEASE", "client_id": "anna" }
```
