"""Tests af WebSocket-API'et. Kraever at serveren koerer paa localhost:5105.

pip install -r requirements.txt
pytest -v
"""
import json
from concurrent.futures import ThreadPoolExecutor

import pytest
from websockets.exceptions import ConnectionClosed, InvalidStatus
from websockets.sync.client import connect

URL = "ws://localhost:5105/ws/seating"


class Client:
    def __init__(self, client_id, screening_id=7):
        self.client_id, self.screening_id = client_id, screening_id
        self.socket = connect(URL).__enter__()

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.socket.close()

    def send(self, message_type, seat_id, **override):
        self.socket.send(json.dumps({"type": message_type, "screeningId": self.screening_id, "seatId": seat_id,
                                     "clientId": self.client_id, **override}))

    def reserve(self, seat_id, **override):
        self.send("reserveSeat", seat_id, **override)
        return self.receive()

    def select(self, seat_id, **override):
        self.send("seatAction", seat_id, action="select", **override)

    def release(self, seat_id):
        self.send("seatAction", seat_id, action="release")

    def receive(self):
        return json.loads(self.socket.recv(timeout=10))


def update(seat_id, status, by_client):
    return {"type": "seatUpdate", "seatId": seat_id, "status": status, "byClient": by_client, "message": ""}


def assert_error(code, response):
    assert response["type"] == "error" and response["code"] == code


@pytest.fixture(autouse=True)
def release_seats():
    """Frigiv testens saeder bagefter, saa testene kan koeres igen med det samme."""
    yield
    for client_id in ["anna", "bo"] + [f"client-{i}" for i in range(20)]:
        with Client(client_id) as client:
            for seat_id in range(1, 6):
                client.release(seat_id)
                client.receive()


# ---------- reserveSeat (unary) ----------

def test_reserve_seat_ok():
    with Client("anna") as anna:
        response = anna.reserve(1)
    assert response["type"] == "reserveSeatResponse"
    assert response["success"] is True and response["status"] == "Held" and response["expiresAt"]


def test_reserve_taken_seat():
    with Client("anna") as anna, Client("bo") as bo:
        anna.reserve(1)
        assert_error("ALREADY_EXISTS", bo.reserve(1))


@pytest.mark.parametrize("override", [
    {"seatId": 0}, {"screeningId": 0}, {"clientId": ""}, {"clientId": None},
    {"clientId": "<script>alert(1)</script>"},        # XSS
    {"clientId": "x'; DROP TABLE \"SeatHolds\";--"},  # SQL-injection
])
def test_reserve_invalid_input(override):
    with Client("anna") as anna:
        assert_error("INVALID_ARGUMENT", anna.reserve(1, **override))


@pytest.mark.parametrize("override", [{"screeningId": 999}, {"seatId": 999}, {"seatId": 31}])
def test_reserve_not_found(override):
    with Client("anna") as anna:
        assert_error("NOT_FOUND", anna.reserve(1, **override))


def test_only_one_of_20_simultaneous_clients_gets_the_seat():
    def attempt(i):
        with Client(f"client-{i}") as client:
            response = client.reserve(5)
            return response.get("code", "OK")

    with ThreadPoolExecutor(20) as pool:
        results = list(pool.map(attempt, range(20)))
    assert results.count("OK") == 1
    assert results.count("ALREADY_EXISTS") == 19


# ---------- seatAction (bidirectional) ----------

def test_updates_are_broadcast_to_all_clients():
    with Client("anna") as anna, Client("bo") as bo:
        anna.select(1)
        assert anna.receive() == update(1, "Held", "anna")
        bo.select(2)
        assert bo.receive() == anna.receive() == update(2, "Held", "bo")
        anna.release(1)
        assert anna.receive() == bo.receive() == update(1, "Released", "anna")


def test_updates_stay_within_the_screening():
    with Client("anna") as anna, Client("bo", screening_id=8) as other:
        other.select(31)
        assert other.receive() == update(31, "Held", "bo")
        anna.select(1)
        assert anna.receive() == update(1, "Held", "anna")
        other.release(31)
        assert other.receive() == update(31, "Released", "bo")


def test_errors_are_only_sent_to_sender_and_connection_stays_open():
    with Client("anna") as anna, Client("bo") as bo:
        anna.select(1)
        assert anna.receive() == update(1, "Held", "anna")
        bo.select(1)
        assert_error("ALREADY_EXISTS", bo.receive())
        bo.release(1)
        assert_error("FAILED_PRECONDITION", bo.receive())
        bo.select(2)
        assert bo.receive() == anna.receive() == update(2, "Held", "bo")


def test_cannot_change_client():
    with Client("anna") as anna:
        anna.select(1)
        anna.receive()
        anna.select(2, clientId="bo")
        assert_error("INVALID_ARGUMENT", anna.receive())


# ---------- Protokol og sikkerhed ----------

@pytest.mark.parametrize("text", ["ikke json", "null", "[]", '{"type":"ukendt"}', '{"type":"reserveSeat","seatId":"abc"}'])
def test_invalid_message(text):
    with Client("anna") as anna:
        anna.socket.send(text)
        assert_error("INVALID_ARGUMENT", anna.receive())
        assert anna.reserve(1)["success"] is True  # forbindelsen virker stadig


@pytest.mark.parametrize("message, close_code", [("x" * 5000, 1009), (b"binary", 1003)], ids=["too_big", "binary"])
def test_too_big_or_binary_message_closes_connection(message, close_code):
    with Client("anna") as anna:
        anna.socket.send(message)
        with pytest.raises(ConnectionClosed) as error:
            anna.socket.recv(timeout=10)
        assert error.value.rcvd.code == close_code


def test_foreign_origin_is_rejected():
    """CSRF / Cross-Site WebSocket Hijacking"""
    with pytest.raises(InvalidStatus) as error:
        with connect(URL, origin="https://evil.example"):
            pass
    assert error.value.response.status_code == 403


def test_allowed_origin_is_accepted():
    with connect(URL, origin="http://localhost:5105"):
        pass
