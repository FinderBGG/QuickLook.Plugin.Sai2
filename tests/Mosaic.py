from pathlib import Path
from struct import pack,unpack_from,pack_into
import hashlib
import sys
root=Path(sys.argv[1]).resolve()
s=(root/'A01.sai2').read_bytes()
assert s[:16]==b'SAI-CANVAS-TYPE0' and unpack_from('<II',s,20)==(512,512)
n=unpack_from('<I',s,32)[0]
entries=[unpack_from('<4sIQ',s,64+i*16) for i in range(n)]
start=next(o for t,id_,o in entries if t==b'intg')
assert s[start:start+4]==b'dpcm'
sizes=unpack_from('<4I',s,start+4)
pos=start+20
cells=[]; delimiters=[]
for y in range(2):
    for x in range(2):
        sz=sizes[y*2+x]
        tile=s[pos:pos+sz]
        assert tile[1]==x
        cells.append(tile)
        pos+=sz
    assert s[pos+1]==2
    delimiters.append(s[pos:pos+2]);pos+=2
for nx,ny in [(2,2),(8,8),(16,16),(32,16),(40,2),(2,32)]:
    header=bytearray(s[:64])
    pack_into('<II',header,20,256*nx,256*ny)
    pack_into('<I',header,32,1)
    table=pack('<4sIQ',b'intg',0,80)
    dest=root/('grid-%dx%d.sai2'%(256*nx,256*ny))
    with dest.open('wb') as f:
        f.write(header+table+b'dpcm')
        for y in range(ny):
            for x in range(nx):
                f.write(pack('<I',sizes[(y%2)*2+x%2]))
        for y in range(ny):
            for x in range(nx):
                tile=cells[(y%2)*2+x%2]
                f.write(tile[:1]+bytes([x])+tile[2:])
            f.write(delimiters[y%2][:1]+bytes([nx]))
    print(dest.name,dest.stat().st_size,hashlib.sha256(dest.read_bytes()).hexdigest())
