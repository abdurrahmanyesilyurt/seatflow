"""Runs the handlers on the JSON the .NET services really publish.

`contracts/*.json` at the repository root is written and checked by `tests/SeatFlow.Contracts.Tests`, so a field
renamed on either side fails a build instead of filling the dead-letter queue.
"""

import json
from pathlib import Path

import pytest

from app.emails import RENDERERS, render

CONTRACTS = Path(__file__).resolve().parents[3] / "contracts"


@pytest.mark.parametrize("message_type", RENDERERS)
def test_renders_the_published_contract(message_type: str) -> None:
    payload = json.loads((CONTRACTS / f"{message_type}.json").read_text(encoding="utf-8"))

    email = render(message_type, payload)

    assert email.recipient == payload["userEmail"]
    assert email.booking_id == payload["bookingId"]
    assert payload["eventTitle"] in email.subject
    assert payload["bookingId"] in email.body


def test_handles_every_booking_event() -> None:
    published = {path.stem for path in CONTRACTS.glob("booking.*.json")}

    assert published == set(RENDERERS)
