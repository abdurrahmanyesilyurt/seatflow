"""The other tests never load the telemetry setup, so an OpenTelemetry update could break only the running container."""

import importlib


def test_telemetry_setup_can_be_imported() -> None:
    assert callable(importlib.import_module("app.telemetry").setup_telemetry)
