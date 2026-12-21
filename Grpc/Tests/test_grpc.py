"""Tests af gRPC-API'et. Kraever at serveren koerer paa localhost:5104.

pip install -r requirements.txt
pytest -v
"""
import queue
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import grpc
import pytest
from grpc_tools import protoc

# Generer Python-klienten ud fra den samme proto-fil, som serveren bruger
PROTO_DIR = Path(__file__).parent.parent / "CineNord.Grpc" / "Protos"
OUT_DIR = tempfile.mkdtemp()
protoc.main(["", f"-I{PROTO_DIR}", f"-I{Path(protoc.__file__).parent / '_proto'}",
             f"--python_out={OUT_DIR}", f"--grpc_python_out={OUT_DIR}", "seating.proto"])
sys.path.insert(0, OUT_DIR)
import seating_pb2 as pb  # noqa: E402
import seating_pb2_grpc as pb_grpc  # noqa: E402

SELECT, RELEASE = pb.SEAT_ACTION_TYPE_SELECT, pb.SEAT_ACTION_TYPE_RELEASE
stub = pb_grpc.SeatingServiceStub(grpc.insecure_channel("localhost:5104"))


class Client:
    """En klient med en aaben SeatSelection-stream."""

    def __init__(self, client_id, screening_id=7):
        self.client_id, self.screening_id = client_id, screening_id
        self._out = queue.Queue()
        self.stream = stub.SeatSelection(iter(self._out.get, None), timeout=10)

    def send(self, action, seat_id, **override):
        self._out.put(pb.SeatAction(**{"screening_id": self.screening_id, "seat_id": seat_id,
                                       "action": action, "client_id": self.client_id, **override}))

    def receive(self):
        u = next(self.stream)
        return u.seat_id, u.status, u.by_client

    def close(self):
        self._out.put(None)


def reserve(seat_id, client_id="anna", screening_id=7):
    return stub.ReserveSeat(pb.ReserveSeatRequest(
        screening_id=screening_id, seat_id=seat_id, client_id=client_id), timeout=10)


def assert_error(code, call):
    with pytest.raises(grpc.RpcError) as error:
        call()
    assert error.value.code() == code


@pytest.fixture(autouse=True)
def release_seats():
    """Frigiv testens saeder bagefter, saa testene kan koeres igen med det samme."""
    yield
    for client_id in ["anna", "bo"] + [f"client-{i}" for i in range(20)]:
        client = Client(client_id)
        for seat_id in range(1, 6):
            client.send(RELEASE, seat_id)
        client.close()
        list(client.stream)


# ---------- ReserveSeat (unary) ----------

def test_reserve_seat_ok():
    response = reserve(1)
    assert response.success and response.status == "Held"
    assert response.expires_at.seconds > 0


def test_reserve_own_seat_again_extends_hold():
    first = reserve(1).expires_at.ToDatetime()
    assert reserve(1).expires_at.ToDatetime() > first


def test_reserve_taken_seat():
    reserve(1, "anna")
    assert_error(grpc.StatusCode.ALREADY_EXISTS, lambda: reserve(1, "bo"))


@pytest.mark.parametrize("seat_id, client_id, screening_id", [
    (0, "anna", 7), (-1, "anna", 7), (1, "anna", 0), (1, "", 7),
    (1, "<script>alert(1)</script>", 7),      # XSS
    (1, "x'; DROP TABLE \"SeatHolds\";--", 7),  # SQL-injection
])
def test_reserve_invalid_input(seat_id, client_id, screening_id):
    assert_error(grpc.StatusCode.INVALID_ARGUMENT, lambda: reserve(seat_id, client_id, screening_id))


@pytest.mark.parametrize("seat_id, screening_id", [
    (1, 999),   # forestillingen findes ikke
    (999, 7),   # saedet findes ikke
    (31, 7),    # saedet ligger i en anden sal
])
def test_reserve_not_found(seat_id, screening_id):
    assert_error(grpc.StatusCode.NOT_FOUND, lambda: reserve(seat_id, screening_id=screening_id))


def test_only_one_of_20_simultaneous_clients_gets_the_seat():
    def attempt(i):
        try:
            reserve(5, f"client-{i}")
            return "OK"
        except grpc.RpcError as error:
            return error.code().name

    with ThreadPoolExecutor(20) as pool:
        results = list(pool.map(attempt, range(20)))
    assert results.count("OK") == 1
    assert results.count("ALREADY_EXISTS") == 19


# ---------- SeatSelection (bidirectional) ----------

def test_updates_are_broadcast_to_all_clients():
    anna, bo = Client("anna"), Client("bo")
    anna.send(SELECT, 1)
    assert anna.receive() == (1, "Held", "anna")
    bo.send(SELECT, 2)
    assert bo.receive() == (2, "Held", "bo")
    assert anna.receive() == (2, "Held", "bo")
    anna.send(RELEASE, 1)
    assert anna.receive() == (1, "Released", "anna")
    assert bo.receive() == (1, "Released", "anna")
    reserve(3, "anna")  # unary-kaldet sendes ogsaa ud
    assert anna.receive() == bo.receive() == (3, "Held", "anna")
    anna.close()
    bo.close()


def test_updates_stay_within_the_screening():
    anna, other = Client("anna"), Client("bo", screening_id=8)
    other.send(SELECT, 31)
    assert other.receive() == (31, "Held", "bo")
    anna.send(SELECT, 1)
    assert anna.receive() == (1, "Held", "anna")
    other.send(RELEASE, 31)
    assert other.receive() == (31, "Released", "bo")
    anna.close()
    other.close()


def test_rejected_action_is_only_sent_to_sender_and_stream_continues():
    anna, bo = Client("anna"), Client("bo")
    anna.send(SELECT, 1)
    assert anna.receive() == (1, "Held", "anna")
    bo.send(SELECT, 1)       # optaget
    assert bo.receive() == (1, "Rejected", "bo")
    bo.send(RELEASE, 1)      # ikke bo's saede
    assert bo.receive() == (1, "Rejected", "bo")
    bo.send(SELECT, 999)     # findes ikke
    assert bo.receive() == (999, "Rejected", "bo")
    bo.send(SELECT, 2)       # streamen virker stadig
    assert bo.receive() == (2, "Held", "bo")
    assert anna.receive() == (2, "Held", "bo")
    anna.close()
    bo.close()


def test_stream_unknown_screening():
    client = Client("anna", screening_id=999)
    client.send(SELECT, 1)
    assert_error(grpc.StatusCode.NOT_FOUND, client.receive)


def test_stream_without_client_id():
    client = Client("")
    client.send(SELECT, 1)
    assert_error(grpc.StatusCode.INVALID_ARGUMENT, client.receive)


def test_stream_cannot_change_client():
    client = Client("anna")
    client.send(SELECT, 1)
    client.receive()
    client.send(SELECT, 2, client_id="bo")
    assert_error(grpc.StatusCode.INVALID_ARGUMENT, client.receive)
