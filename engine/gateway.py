"""Select the active physical IPv4 gateway. Limit device reads to that gateway."""
import profile_config
import ctypes as c
from ctypes import wintypes as w
import socket,ipaddress,struct,hashlib,time,re,http.client
from urllib.parse import urlsplit,urljoin
from xml.etree import ElementTree as ET
import winlocal as nw

class Link(c.Structure):
    _fields_=[('luid',c.c_uint64),('index',w.DWORD),('guid',c.c_byte*16),
        ('alias',c.c_wchar*257),('description',c.c_wchar*257),('size',w.DWORD),
        ('mac',c.c_ubyte*32),('permanent',c.c_ubyte*32),('mtu',w.DWORD),('kind',w.DWORD),
        ('medium',w.DWORD*5),('flags',c.c_byte),('oper',w.DWORD),('admin',w.DWORD),('media',w.DWORD),
        ('network',c.c_byte*16),('connection',w.DWORD),('txSpeed',c.c_uint64),('rxSpeed',c.c_uint64),
        ('rx',c.c_uint64),('rxOther',c.c_uint64*8),('tx',c.c_uint64),('txOther',c.c_uint64*8)]

def adapter(index):
    row=Link()
    row.index=index
    if index and nw.api.GetIfEntry2(c.byref(row))==0 and row.oper==1:return row

def local_counts(index):
    r=adapter(index)
    if r is None:return {}
    return {'Received':r.rx,'Sent':r.tx,'packetsReceived':r.rxOther[0]+r.rxOther[1],
        'packetsSent':r.txOther[0]+r.txOther[1]}

private_ranges=tuple(map(ipaddress.ip_network,['10.0.0.0/8','192.168.0.0/16','172.16.0.0/12','100.64.0.0/10']))
def private(ip):
    try:return any(ipaddress.ip_address(ip) in n for n in private_ranges)
    except ValueError:return False

def who():
    # Windows route lookup, without transmitting a probe.
    route=(w.DWORD*14)()
    if nw.api.GetBestRoute(nw.addr('1.1.1.1'),0,c.byref(route)):return {}
    gw=socket.inet_ntoa(struct.pack('<I',route[3]))
    idx=route[4]
    nic=adapter(idx)
    if not nic or nic.kind not in (6,71) or not private(gw):return {}
    with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as s:
        s.connect((gw,1900));addr=s.getsockname()[0]
    mac=nw.cached(idx,gw).get(gw,('',False))[0]
    key=hashlib.sha256((gw+'@'+mac).encode()).hexdigest()[:24] if mac else ''
    home=gw=='192.168.1.1' and bool(profile_config.ROUTER_MAC) and mac==profile_config.ROUTER_MAC
    return dict(gateway=gw,index=idx,ip=addr,mac=mac,key=key,home=home,link='Wi-Fi' if nic.kind==71 else 'Ethernet')

def gateway_only(url,gw):
    try:
        u=urlsplit(url)
        return private(gw) and u.scheme=='http' and u.hostname==gw and not u.username and not u.password and not u.fragment and (u.port is None or u.port>0)
    except Exception:return False

def fetch(url,gw):
    if not gateway_only(url,gw):raise ValueError('Different gateway')
    u=urlsplit(url)
    conn=http.client.HTTPConnection(gw,u.port or 80,timeout=2)
    try:
        conn.request('GET',u.path or '/')
        r=conn.getresponse()
        if r.status!=200:raise ValueError('No public gateway information')
        return r.read(220000)
    finally:conn.close()

def safe(value):
    return ' '.join(re.sub(r'[^\w .:+()/-]',' ',str(value or '')).split())[:72]

def is_c20(name):
    # Match the product name, not C20i, C20W, C200, or a UPnP revision.
    return bool(re.fullmatch(r'(?:TP[- ]?Link\s+)?Archer[\s_-]*C20',safe(name),re.I))

def archer(info):
    info.update(kind='archer-c20',brand='TP-Link',model='Archer C20')

def landing(data):
    raw=data.decode('utf-8','replace')
    info={}
    title=re.search(r'<title[^>]*>([^<]{1,100})</title>',raw,re.I)
    title=safe(title[1]) if title else ''
    if title.upper()=='IRANCELL' and 'tbarouter_username' in raw:
        info.update(brand='Irancell',kind='irancell')
    elif title and title.lower() not in ('login','welcome','home','index','router','sign in'):
        info['page']=title
    name=re.search(r'\b(?:modelName|modelNumber|productModel|productName)\b["\x27]?\s*[:=]\s*["\x27]([A-Za-z0-9._ -]{3,48})["\x27]',raw,re.I)
    if name and re.search(r'[0-9]',name[1]):info['model']=safe(name[1])
    if info.get('kind')!='irancell' and is_c20(info.get('model') or title):
        archer(info)
    return info

def descriptor(xml, location, net, info):
    gw=net['gateway']
    if not gateway_only(location,gw) or b'<!DOCTYPE' in xml.upper():return None
    root=ET.fromstring(xml)
    for el in root.iter():el.tag=el.tag.split('}')[-1]
    device=root.find('device')
    if device is None or 'InternetGatewayDevice:' not in device.findtext('deviceType',''):return None
    model=safe(device.findtext('modelName'))
    brand=safe(device.findtext('manufacturer'))
    if net['home'] and model!='TL-WR840N':return None
    if model:info['model']=model
    if brand and not info.get('brand'):info['brand']=brand
    if not net['home'] and info.get('kind')!='irancell':
        if is_c20(info.get('model')) and (not brand or re.match(r'^TP[- ]?Link\b',brand,re.I)):
            archer(info)
            for key,tags in [('upnpModel',('modelNumber',)),('hardware',('hardwareVersion','hardwareRevision')),
                             ('firmware',('firmwareVersion','softwareVersion'))]:
                for tag in tags:
                    value=safe(device.findtext(tag))
                    if value:
                        info[key]=value
                        break
        elif info.get('kind')=='archer-c20':
            info.update(kind='generic',brand=brand)
    services={}
    for service in device.iter('service'):
        typ=service.findtext('serviceType','')
        path=service.findtext('controlURL','').strip()
        if path and re.fullmatch(r'urn:schemas-upnp-org:service:(WANCommonInterfaceConfig|WANIPConnection|WANPPPConnection):[12]',typ):
            endpoint=urljoin(location,path)
            if gateway_only(endpoint,gw):services[typ.split(':')[-2]]=(endpoint,typ,gw)
    if info.get('kind')=='archer-c20':
        info['upnp']=True
        info['wanCommon']='WANCommonInterfaceConfig' in services
        info['wanService']=' / '.join(n for n in ('IP','PPP') if 'WAN'+n+'Connection' in services)
    if 'WANIPConnection' not in services and 'WANPPPConnection' in services:
        services['WANIPConnection']=services['WANPPPConnection']
    return services

def detect(net):
    gw=net['gateway']
    info=dict(kind='generic',gateway=gw)
    if net['home']:
        info.update(brand='TP-Link',model='TL-WR840N',kind='tplink')
    else:
        try:info.update(landing(fetch('http://'+gw+'/',gw)))
        except Exception:pass
    dev={}
    try:
        with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as s:
            s.bind((net['ip'],0))
            s.setsockopt(socket.IPPROTO_IP,socket.IP_MULTICAST_IF,socket.inet_aton(net['ip']))
            s.setsockopt(socket.IPPROTO_IP,socket.IP_MULTICAST_TTL,1)
            s.sendto(b'M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: "ssdp:discover"\r\nMX: 1\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n',('239.255.255.250',1900))
            deadline=time.monotonic()+1.8
            while time.monotonic()<deadline:
                s.settimeout(max(.01,deadline-time.monotonic()))
                buf,peer=s.recvfrom(8192)
                if peer[0]!=gw:continue
                match=re.search(r'(?im)^location:\s*(\S+)',buf.decode(errors='ignore'))
                if not match or not gateway_only(match[1],gw):continue
                parsed=descriptor(fetch(match[1],gw),match[1],net,info)
                if parsed is None:continue
                dev=parsed
                break
    except Exception:pass
    return info,dev
