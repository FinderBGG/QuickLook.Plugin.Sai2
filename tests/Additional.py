"""Create normal tile fixtures and optional thumbnail previews for the regression suite."""
from struct import pack,unpack_from,pack_into
from pathlib import Path
import sys
root=Path(sys.argv[1]).resolve()
synthetic='--generated' in sys.argv
if synthetic:
    s=b'SAI-CANVAS-TYPE0'+bytes(48)
else:
    s=(root/'A01.sai2').read_bytes()
    table=[unpack_from('<4sIQ',s,64+16*i) for i in range(unpack_from('<I',s,32)[0])]
    a=next(p for t,k,p in table if t==b'thum')
    b=next(p for t,k,p in table if t==b'intg')
    thumb=s[a:b]
    # The original thumbnail tests the quick-frame path only, it is not a reference for the final mosaic.
    grid=(root/'grid-8192x4096.sai2').read_bytes()
    header=bytearray(grid[:64])
    pack_into('<I',header,32,2)
    index=pack('<4sIQ4sIQ',b'thum',0,96,b'intg',0,96+len(thumb))
    (root/'grid-with-thumb.sai2').write_bytes(header+index+thumb+grid[80:])
    header=bytearray(s[:64])
    pack_into('<I',header,32,1)
    (root/'thumb-only.sai2').write_bytes(header+pack('<4sIQ',b'thum',0,80)+thumb)

# A solid RGBA tile can be represented by one delta per channel, followed by zero deltas.
def line(w,values):
    bits=0
    n=0
    def put(v,width):
        nonlocal n,bits
        bits|=v<<n
        n+=width
    for v in values:
        count=w
        if v:
            t=(v+1).bit_length()-1
            z=t//2
            put(1<<z,z+1)
            put(t%2,1)
            put(v+1-(1<<t),t+1)
            count-=1
        while count>=8:
            run=min(count,135)
            put(128,8);put(1,1);put(run-8,7)
            count-=run
        for _ in range(count):put(1,2)
    return bits.to_bytes((n+7)//8,'little')
def canvas(w,h):
    header=bytearray(s[:64])
    header[17]=0
    pack_into('<II',header,20,w,h)
    pack_into('<I',header,32,1)
    n=(w+255)//256
    sizes,rows=[],[]
    for y in range((h+255)//256):
        for x in range(n):
            tw,th=min(w-256*x,256),min(h-256*y,256)
            rgba=[0,0,0,0] if (x+y)%3==0 else [15,75,201,128 if x%2 else 255]
            tile=bytes([0,x])+line(tw,rgba)+line(tw,[0,0,0,0])*(th-1)
            sizes.append(pack('<I',len(tile)))
            rows.append(tile)
        rows.append(bytes([0,n]))
    (root/f'rgba-{w}x{h}.sai2').write_bytes(header+pack('<4sIQ',b'intg',0,80)+b'dpcm'+b''.join(sizes+rows))
for pair in [(257,259),(4099,2077),(1,1)]:
    canvas(*pair)
if synthetic:
    canvas(512,512)
    (root/'A01.sai2').write_bytes((root/'rgba-512x512.sai2').read_bytes())
