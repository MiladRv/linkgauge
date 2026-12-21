"""Read-only local measurements for LinkGauge. Python 3.10+."""
import profile_config
import winlocal as native
import concurrent.futures as cf
import datetime, html, http.client, json, os, re, socket, subprocess, time
from urllib.parse import urlsplit, urljoin
from xml.etree import ElementTree as ET

GATEWAY='192.168.1.1'
PRINTER=profile_config.PRINTER_IP
MODEL='TL-WR840N'
POOL=cf.ThreadPoolExecutor(10)

def command(*args):
    try:
        return subprocess.run(args,capture_output=True,timeout=5,creationflags=0x08000000).stdout.decode(errors='replace')
    except (OSError,subprocess.TimeoutExpired):
        return ''

def number(pattern, source):
    m=re.search(pattern, source, re.I)
    return int(m[1]) if m else None

def ping(ip):
    try:return native.latency(ip)
    except (AttributeError,OSError):pass
    result=command('ping.exe','-4','-n','1','-w','1700',ip)
    if 'ttl=' not in result.lower(): return None
    return number(r'[=<]\s*(\d+)\s*ms',result)

def internet():
    for ip in ('1.1.1.1','8.8.8.8'):
        latency=ping(ip)
        if latency is not None: return True,latency,ip
    for target in ('www.microsoft.com','www.cloudflare.com'):
        try:
            with socket.create_connection((target,443),timeout=2): return True,None,target
        except OSError: pass
    return False,None,None

def wifi():
    try:
        # A wired default route does not need a WLAN process on every check.
        if native.interface()[2]==6:return {'home':False}
    except OSError:pass
    info=command('netsh.exe','wlan','show','interfaces')
    out={'home':False}
    for line in info.splitlines():
        key,_,val=line.partition(':')
        key=key.strip().lower()
        if key in ['band','channel','radio type','authentication','signal','receive rate (mbps)','transmit rate (mbps)','ssid']:
            out[key]=val.strip()
    return out

def local_ip():
    try:
        with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as s:
            s.connect((GATEWAY,1900))
            return s.getsockname()[0]
    except OSError: return ''

def home_link(addr, wireless):
    import gateway
    try:
        net=gateway.who()
        if net.get('home') and net['ip']==addr:return net['link']
    except OSError:pass
    return None

def request(url, data=None, headers=None, timeout=3, gateway=None):
    u=urlsplit(url)
    if u.scheme!='http' or u.hostname not in ((gateway,) if gateway else (GATEWAY,PRINTER)): raise ValueError('Non-local device')
    conn=http.client.HTTPConnection(u.hostname,u.port or 80,timeout=timeout)
    try:
        conn.request('POST' if data else 'GET',u.path or '/',body=data,headers=headers or {})
        response=conn.getresponse()
        if response.status!=200: raise ValueError(response.status)
        return response.read(400000)
    finally: conn.close()

def discover():
    addr=local_ip()
    if not addr.startswith('192.168.1.'): return {}
    with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as s:
        s.bind((addr,0))
        s.settimeout(2)
        s.sendto(b'M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: "ssdp:discover"\r\nMX: 1\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n',('239.255.255.250',1900))
        for _ in range(4):
            buf,peer=s.recvfrom(4096)
            if peer[0]!=GATEWAY: continue
            url=re.search(r'(?im)^location:\s*(\S+)',buf.decode(errors='ignore'))[1]
            if urlsplit(url).hostname!=GATEWAY: continue
            root=ET.fromstring(request(url))
            for el in root.iter(): el.tag=el.tag.split('}')[-1]
            if root.findtext('.//modelName')!=MODEL: continue
            output={'model':MODEL,'version':root.findtext('.//modelNumber')}
            for service in root.iter('service'):
                typ=service.findtext('serviceType','')
                if typ in ['urn:schemas-upnp-org:service:WANIPConnection:1','urn:schemas-upnp-org:service:WANCommonInterfaceConfig:1']:
                    endpoint=urljoin(url,service.findtext('controlURL'))
                    if urlsplit(endpoint).hostname==GATEWAY: output[typ.split(':')[-2]]=(endpoint,typ)
            return output
    return {}

def read(service,action):
    if action not in ('GetTotalBytesReceived','GetTotalBytesSent','GetStatusInfo','GetTotalPacketsReceived','GetTotalPacketsSent','GetCommonLinkProperties'): raise ValueError()
    url,typ=service[:2]
    body=f'<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/"><s:Body><u:{action} xmlns:u="{typ}"></u:{action}></s:Body></s:Envelope>'
    data=request(url,body.encode(),{'Content-Type':'text/xml; charset="utf-8"','SOAPAction':f'"{typ}#{action}"'},2,service[2] if len(service)>2 else None)
    return {e.tag.split('}')[-1]:e.text for e in ET.fromstring(data).iter() if e.tag.split('}')[-1].startswith('New')}

def byte_counts(dev):
    counts={}
    for end in ('Received','Sent'):
        try:
            key='TotalBytes'+end
            counts[end]=int(read(dev['WANCommonInterfaceConfig'],'Get'+key)['New'+key])
        except Exception: pass
    return counts

def counters(dev):
    counts=byte_counts(dev)
    try:
        status=read(dev['WANIPConnection'],'GetStatusInfo')
        counts['wan']=status.get('NewConnectionStatus')
        counts['wanError']=status.get('NewLastConnectionError')
    except Exception: pass
    for end in ('Received','Sent'):
        try:
            key='TotalPackets'+end
            counts['packets'+end]=int(read(dev['WANCommonInterfaceConfig'],'Get'+key)['New'+key])
        except Exception: pass
    try:
        counts['physical']=read(dev['WANCommonInterfaceConfig'],'GetCommonLinkProperties').get('NewPhysicalLinkStatus')
    except Exception: pass
    return counts

def getpage(path='/'):
    if not PRINTER: raise ValueError('Printer not configured')
    return request('http://'+PRINTER+path,timeout=4).decode('utf-8','replace')

def clean(source):
    return ' '.join(html.unescape(re.sub(r'<[^>]*>',' ',source)).split())
