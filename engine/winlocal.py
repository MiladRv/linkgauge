"""Windows IP Helper, limited to the laptop's selected home interface."""
import ctypes as c
import socket
from ctypes import wintypes as w

api=c.WinDLL('iphlpapi.dll')
class Neighbor(c.Structure):
    _fields_=[('address',c.c_ubyte*28),('index',w.DWORD),('luid',c.c_uint64),
              ('mac',c.c_ubyte*32),('length',w.DWORD),('state',w.DWORD),
              ('flags',c.c_ubyte),('last',w.DWORD)]
class Table(c.Structure):
    _fields_=[('count',w.DWORD),('rows',Neighbor*1)]
class Card(c.Structure):
    # IP_ADAPTER_ADDRESSES through IfType
    _fields_=[('length',w.DWORD),('index',w.DWORD),('next',c.c_void_p),
              ('pointers',c.c_void_p*8),('mac',c.c_ubyte*8),('size',w.DWORD),
              ('flags',w.DWORD),('mtu',w.DWORD),('kind',w.DWORD)]
def addr(ip):
    return int.from_bytes(socket.inet_aton(ip),'little')
def interface():
    i=w.DWORD()
    if api.GetBestInterface(addr('192.168.1.1'),c.byref(i)):return 0,'',0
    size=w.DWORD(16384)
    for _ in range(3):
        buf=c.create_string_buffer(size.value)
        status=api.GetAdaptersAddresses(socket.AF_INET,0x0F,None,buf,c.byref(size))
        if status==111:continue
        if status:break
        pointer=c.addressof(buf)
        while pointer:
            row=Card.from_address(pointer)
            if row.index==i.value and row.size==6:
                return i.value,bytes(row.mac[:6]).hex('-').upper(),row.kind
            pointer=row.next
        break
    return i.value,'',0

def cached(index,only=None):
    pointer=c.c_void_p()
    if not index or api.GetIpNetTable2(socket.AF_INET,c.byref(pointer)) or not pointer.value:return {}
    try:
        table=Table.from_address(pointer.value)
        rows=(Neighbor*table.count).from_address(pointer.value+Table.rows.offset)
        out={}
        for r in rows:
            if r.index!=index or r.length!=6 or r.state<2 or r.flags&2:continue
            ip=socket.inet_ntoa(bytes(r.address[4:8]))
            if (only is not None and ip==only) or (only is None and ip.startswith('192.168.1.')):
                out[ip]=(bytes(r.mac[:6]).hex('-').upper(),r.state==5)
        return out
    finally:
        api.FreeMibTable(pointer)

api.IcmpCreateFile.restype=w.HANDLE
api.IcmpCloseHandle.argtypes=[w.HANDLE]
api.IcmpSendEcho.argtypes=[w.HANDLE,w.DWORD,c.c_void_p,w.WORD,c.c_void_p,c.c_void_p,w.DWORD,w.DWORD]
def latency(ip):
    h=api.IcmpCreateFile()
    if not h or h==c.c_void_p(-1).value:raise OSError()
    try:
        reply=c.create_string_buffer(256)
        if api.IcmpSendEcho(h,addr(ip),b'NET',3,None,reply,len(reply),1700):
            if w.DWORD.from_buffer(reply,4).value==0:
                return w.DWORD.from_buffer(reply,8).value
    finally:
        api.IcmpCloseHandle(h)
