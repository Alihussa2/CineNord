// Testside for SSE-API'et: forbinder til en forestilling og viser sæde-events live.
// Sikkerhed (XSS): al tekst sættes med textContent og aldrig innerHTML.
// Så selv hvis data indeholdt <script>, ville det bare blive vist som tekst og ikke køre.

// Find HTML-elementerne fra index.html, så vi kan læse og ændre dem
const screeningInput = document.getElementById("screening");
const connectBtn = document.getElementById("connect");
const disconnectBtn = document.getElementById("disconnect");
const statusEl = document.getElementById("status");
const infoEl = document.getElementById("info");
const logEl = document.getElementById("log");

// Tællere for hver type event, og den aktive SSE-forbindelse (null = ingen forbindelse)
const counts = { held: 0, booked: 0, released: 0 };
let source = null;

// Viser en statustekst øverst. cssClass bestemmer farven (fx "error" = rød, se app.css)
function setStatus(text, cssClass = "") {
    statusEl.textContent = text;
    statusEl.className = cssClass;
}

// Skriver de tre tællere ud på siden (Reserveret / Købt / Frigivet)
function updateCounts() {
    document.getElementById("count-held").textContent = counts.held;
    document.getElementById("count-booked").textContent = counts.booked;
    document.getElementById("count-released").textContent = counts.released;
}

// Tilføjer en ny linje i listen. prepend = nyeste event øverst
function addLogLine(text, cssClass) {
    const li = document.createElement("li");
    li.textContent = text;
    li.className = cssClass;
    logEl.prepend(li); // nyeste øverst
}

// Kaldes for hvert sæde-event fra serveren.
// type = "held", "booked" eller "released". event.data er JSON-teksten fra "data:"-linjen.
// event.lastEventId er tallet fra "id:"-linjen.
function handleSeatEvent(type, event) {
    const data = JSON.parse(event.data);
    const time = new Date(data.createdAt).toLocaleTimeString("da-DK");
    counts[type]++;
    updateCounts();
    addLogLine(`#${event.lastEventId}  ${time}  Sæde ${data.seatId}: ${data.status} (${data.clientId})`, type);
}

// Kaldes når man trykker "Følg forestilling"
function connect() {
    // Tjek at id er et helt tal på 1 eller mere, før vi kalder serveren
    const id = Number(screeningInput.value);
    if (!Number.isInteger(id) || id < 1) {
        setStatus("Skriv et gyldigt forestillings-id (1 eller mere)", "error");
        return;
    }

    // Luk en evt. gammel forbindelse og nulstil tællere og liste
    disconnect();
    counts.held = counts.booked = counts.released = 0;
    updateCounts();
    logEl.replaceChildren();
    infoEl.textContent = "";

    // Åbn SSE-forbindelsen. EventSource er browserens indbyggede SSE-klient:
    // den holder forbindelsen åben og genforbinder selv med Last-Event-ID, hvis den ryger.
    setStatus(`Forbinder til forestilling ${id}...`);
    source = new EventSource(`/v1/screenings/${id}/seat-events`);

    // Lyt på "connected"-eventet: vis film, sal og tidspunkt
    source.addEventListener("connected", e => {
        const s = JSON.parse(e.data);
        const start = new Date(s.startsAt).toLocaleString("da-DK");
        infoEl.textContent = `${s.movieTitle} - ${s.auditoriumName} - ${start}`;
        setStatus(`Forbundet til forestilling ${id}. Venter på sæde-events...`, "booked");
    });

    // Lyt på de tre slags sæde-events (navnene matcher "event:"-linjen fra serveren)
    source.addEventListener("seat_held", e => handleSeatEvent("held", e));
    source.addEventListener("seat_booked", e => handleSeatEvent("booked", e));
    source.addEventListener("seat_released", e => handleSeatEvent("released", e));

    // Fejl: enten svarede serveren med en fejl (fx 404), eller forbindelsen røg
    source.onerror = () => {
        if (source.readyState === EventSource.CLOSED) {
            // CLOSED = browseren giver op, fordi serveren ikke sendte en stream (fx 404).
            // disconnect() først, ellers overskriver den fejlbeskeden med "Ikke forbundet".
            disconnect();
            setStatus(`Kunne ikke følge forestilling ${id} (findes den?)`, "error");
        } else {
            // Forbindelsen røg - browseren prøver selv igen med Last-Event-ID
            setStatus("Forbindelsen blev afbrudt. Prøver igen...", "error");
        }
    };

    // Kun "Stop" kan trykkes, mens vi er forbundet
    connectBtn.disabled = true;
    disconnectBtn.disabled = false;
}

// Kaldes når man trykker "Stop": lukker forbindelsen til serveren
function disconnect() {
    if (source) {
        source.close();
        source = null;
        setStatus("Ikke forbundet");
    }
    connectBtn.disabled = false;
    disconnectBtn.disabled = true;
}

// Kobl knapperne til funktionerne
connectBtn.addEventListener("click", connect);
disconnectBtn.addEventListener("click", disconnect);
