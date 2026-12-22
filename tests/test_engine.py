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
    import gateway as g
    import modems
    from unittest.mock import patch
    net = dict(gateway="192.168.50.1", ip="192.168.50.10", home=False, index=12, key="a"*24)
    location = "http://192.168.50.1:5050/root.xml"
    xml = b"""<root xmlns="urn:schemas-upnp-org:device-1-0"><device>
    <deviceType>urn:schemas-upnp-org:device:InternetGatewayDevice:1</deviceType>
    <manufacturer>TP-Link</manufacturer><modelName>Archer_C20</modelName><modelNumber>5.0</modelNumber>
    <serviceList><service><serviceType>urn:schemas-upnp-org:service:WANCommonInterfaceConfig:1</serviceType>
    <controlURL>/wan/common</controlURL></service>
    <service><serviceType>urn:schemas-upnp-org:service:WANPPPConnection:1</serviceType>
    <controlURL>/wan/ppp</controlURL></service>
    <service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType>
    <controlURL>http://192.168.50.2/wan/ip</controlURL></service></serviceList></device></root>"""
    info = dict(kind='generic',gateway=net['gateway'])
    services = g.descriptor(xml, location, net, info)
    assert info['model']=='Archer C20' and info['kind']=='archer-c20' and info['upnpModel']=='5.0'
    assert 'hardware' not in info and 'firmware' not in info
    assert info['wanService']=='PPP' and info['wanCommon']
    assert services['WANIPConnection'][0]=='http://192.168.50.1:5050/wan/ppp'
    assert services['WANCommonInterfaceConfig'][2]==net['gateway']
    assert g.descriptor(xml,location,dict(net,home=True),{}) is None
    assert g.descriptor(xml,"http://192.168.50.2/root.xml",net,{}) is None
    assert g.descriptor(b'<!DOCTYPE root>'+xml,location,net,{}) is None
    other = {}
    g.descriptor(xml.replace(b'Archer_C20',b'Archer C20i'), location, net, other)
    assert other.get('kind')!='archer-c20'
    assert g.landing(b'<title>TP-Link Archer C20</title>')['kind']=='archer-c20'
    assert g.landing(b'var modelName="Archer_C20";')['kind']=='archer-c20'
    assert not g.is_c20('Archer C200')
    with patch.object(home.m,'read',side_effect=[{'NewTotalBytesReceived':'6000'}, {'NewTotalBytesSent':'800'},
            {'NewConnectionStatus':'Connected'}, {'NewTotalPacketsReceived':'10'},
            {'NewTotalPacketsSent':'20'}, {'NewPhysicalLinkStatus':'Up'}]):
        counters=home.m.counters(services)
        assert counters['Received']==6000 and counters['Sent']==800 and counters['physical']=='Up'
    modems.set_network(net,info)
    with patch.object(g,'who',return_value=net):
        for cmd in ['configure','background','connect','archer-reboot','archer-unknown']:
            try: modems.command(cmd)
            except ValueError: pass
            else: raise AssertionError('C20 unexpectedly accepted '+cmd)
        with patch.object(modems,'start_view') as start:
            assert modems.command('archer-status')['ok']
            start.assert_called_once_with('archer-status')
    modems.accept(dict(state='Connected',page='archer',fields=dict(hardware='Rev A',firmware='2.3.4',carrier='Ignore'),
                       leases=[dict(ip='192.168.50.9',name='Tablet'),dict(ip='203.0.113.1')],
                       counters=[dict(ip='192.168.50.9',total=1234),dict(ip='192.168.50.10',total=-1)]))
    modem=modems.view()
    assert len(modem['leases'])==1 and len(modem['counters'])==1 and modem['firmware']=='2.3.4'
    assert 'carrier' not in modem and modem['autoSignIn']=='Off'
    with patch.object(home.x,'now',return_value=modem['devicelistAt']+101):
        assert 'leases' not in modems.view() and 'counters' not in modems.view()
    assert not home.dashboard()['devices']
    with patch.object(g,'who',return_value=dict(net,key='b'*24)):
        try: modems.command('archer-open')
        except ValueError: pass
        else: raise AssertionError('Opened stale gateway')
    modems.set_network({}, {})
    assert 'leases' not in modems.view() and 'firmware' not in modems.view()
    print("Archer identification, WAN services, session boundaries and device tables passed")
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
