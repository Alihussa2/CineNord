// CineNord - følger sæde-events for en forestilling via Server-Sent Events.
// Al tekst sættes med textContent (aldrig innerHTML), så data ikke kan køre som HTML/JS (XSS).

const screeningInput = document.getElementById("screening");
const connectBtn = document.getElementById("connect");
const disconnectBtn = document.getElementById("disconnect");
const statusEl = document.getElementById("status");
const infoEl = document.getElementById("info");
const logEl = document.getElementById("log");

const counts = { held: 0, booked: 0, released: 0 };
let source = null;

function setStatus(text, cssClass = "") {
    statusEl.textContent = text;
    statusEl.className = cssClass;
}

function updateCounts() {
    document.getElementById("count-held").textContent = counts.held;
    document.getElementById("count-booked").textContent = counts.booked;
    document.getElementById("count-released").textContent = counts.released;
}

function addLogLine(text, cssClass) {
    const li = document.createElement("li");
    li.textContent = text;
    li.className = cssClass;
    logEl.prepend(li); // nyeste øverst
}

function handleSeatEvent(type, event) {
    const data = JSON.parse(event.data);
    const time = new Date(data.createdAt).toLocaleTimeString("da-DK");
    counts[type]++;
    updateCounts();
    addLogLine(`#${event.lastEventId}  ${time}  Sæde ${data.seatId}: ${data.status} (${data.clientId})`, type);
}

function connect() {
    const id = Number(screeningInput.value);
    if (!Number.isInteger(id) || id < 1) {
        setStatus("Skriv et gyldigt forestillings-id (1 eller mere)", "error");
        return;
    }

    disconnect();
    counts.held = counts.booked = counts.released = 0;
    updateCounts();
    logEl.replaceChildren();
    infoEl.textContent = "";

    setStatus(`Forbinder til forestilling ${id}...`);
    source = new EventSource(`/v1/screenings/${id}/seat-events`);

    source.addEventListener("connected", e => {
        const s = JSON.parse(e.data);
        const start = new Date(s.startsAt).toLocaleString("da-DK");
        infoEl.textContent = `${s.movieTitle} - ${s.auditoriumName} - ${start}`;
        setStatus(`Forbundet til forestilling ${id}. Venter på sæde-events...`, "booked");
    });

    source.addEventListener("seat_held", e => handleSeatEvent("held", e));
    source.addEventListener("seat_booked", e => handleSeatEvent("booked", e));
    source.addEventListener("seat_released", e => handleSeatEvent("released", e));

    source.onerror = () => {
        if (source.readyState === EventSource.CLOSED) {
            // Serveren svarede ikke med en stream, fx 404 fordi forestillingen ikke findes.
            // disconnect() først, ellers overskriver den fejlbeskeden med "Ikke forbundet".
            disconnect();
            setStatus(`Kunne ikke følge forestilling ${id} (findes den?)`, "error");
        } else {
            // Forbindelsen røg - browseren prøver selv igen med Last-Event-ID
            setStatus("Forbindelsen blev afbrudt. Prøver igen...", "error");
        }
    };

    connectBtn.disabled = true;
    disconnectBtn.disabled = false;
}

function disconnect() {
    if (source) {
        source.close();
        source = null;
        setStatus("Ikke forbundet");
    }
    connectBtn.disabled = false;
    disconnectBtn.disabled = true;
}

connectBtn.addEventListener("click", connect);
disconnectBtn.addEventListener("click", disconnect);