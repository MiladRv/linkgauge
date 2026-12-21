"""Offline smoke checks for the staged embedded runtime."""
import os
from pathlib import Path
import sys
import tempfile

engine = Path(sys.argv[1]).resolve()
sys.path.insert(0, str(engine))
with tempfile.TemporaryDirectory() as empty:
    os.environ['LOCALAPPDATA'] = empty
    import profile_config as config
    assert not config.ROUTER_MAC and not config.PRINTER_IP
    assert config.router_mac("02:00:00:00:00:01") == "02-00-00-00-00-01"
    for value in ("", "bad", "00-00-00-00-00-00", "01-00-00-00-00-01"):
        assert not config.router_mac(value)
    for value in ("", "192.168.1.1", "192.168.1.255", "127.0.0.1", "192.168.1.2/path"):
        assert not config.printer_ip(value)
    assert config.printer_ip("192.168.1.2") == "192.168.1.2"
    import home
    home.init()
    home.x.init()
    data = home.dashboard()
    assert not data['printerIp'] and not data['devices']
    assert home.rate(0, 250000, 2) == 1.0
    assert home.rate(30, 5, 1) is None
    assert home.rate(0, 300, 0) is None
    checks = home.quality.Window()
    checks.add("home", 10, 20, "ICMP", "example")
    health = checks.add("home", 20, 30, "ICMP", "example")[0]["health"]
    assert health["jitter"] == 10 and health["loss"] == 0
    assert checks.add("home", 30, None, "Offline", None)[0]["health"]["loss"] == 33.33
    assert checks.add("mobile", 40, 80, "TCP", "example")[0]["health"]["checks"] == 1
    import json
    # Only the isolated test profile is used. No network workers have started.
    data.update(t=120, ping=42, online=True, wifi={}, scope="laptop")
    Path("mock.json").write_text(json.dumps(data), encoding="utf8")
    import gc
    gc.collect()
print("Empty profile, device configuration and transfer measurements passed")
