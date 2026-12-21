"""Optional, local-only device bindings. Invalid or missing values disable integration."""
import ipaddress
import os
from pathlib import Path
import re
import sys

DATA = (Path(__file__).resolve().parent / "data" if "--preview" in sys.argv
        else Path(os.environ["LOCALAPPDATA"]) / "LinkGauge" / "3" / "data")


def read_setting(path):
    try:
        return path.read_text(encoding="utf-8-sig").strip()
    except (OSError, UnicodeError):
        return ""


def router_mac(value):
    value = value.upper().replace(":", "-")
    if value != "00-00-00-00-00-00" and re.fullmatch(r"[0-9A-F][02468ACE](-[0-9A-F]{2}){5}", value):
        return value
    return ""


def printer_ip(value):
    try:
        ip = ipaddress.IPv4Address(value)
    except ValueError:
        return ""
    if str(ip).startswith("192.168.1.") and 2 <= ip.packed[-1] <= 254:
        return str(ip)
    return ""


ROUTER_MAC = router_mac(read_setting(DATA / "router.txt"))
PRINTER_IP = printer_ip(read_setting(DATA / "printer.txt")) if ROUTER_MAC else ""
