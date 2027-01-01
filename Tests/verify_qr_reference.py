"""Cross-check a direct Python port of PhoneQr's byte/RS/matrix algorithm against ReportLab.
This is not a C# execution test; TestQr.cmd checks the actual C# source on Windows."""
import hashlib
from reportlab.graphics.barcode import qrencoder as qr

SIZE=33
URLs=[
    "http://10.0.0.1:1/0123456789abcdef/",
    "http://192.168.100.255:65535/abcdef0123456789/",
    "http://172.16.254.254:49152/0000000000000000/",
    "x"*62,
]
def mul(a,b):
    result=0
    while b:
        if b&1:result^=a
        a<<=1
        if a&256:a^=0x11d
        b>>=1
    return result
def parity(data):
    g=[1]+[0]*18;root=1
    for i in range(18):
        for j in range(i+1,0,-1):g[j]^=mul(g[j-1],root)
        root=mul(root,2)
    rem=[0]*18
    for x in data:
        factor=x^rem[0]
        rem=[(rem[j+1] if j+1<18 else 0)^mul(g[j+1],factor) for j in range(18)]
    return rem
def encode(text):
    payload=text.encode('ascii');bits=[]
    def append(v,n):bits.extend((v>>i)&1 for i in range(n-1,-1,-1))
    append(4,4);append(len(payload),8)
    for b in payload:append(b,8)
    append(0,min(4,512-len(bits)))
    while len(bits)%8:bits.append(0)
    data=[0]*64;used=len(bits)//8
    for i,b in enumerate(bits):data[i//8]|=b<<(7-i%8)
    for i in range(used,64):data[i]=0xec if (i-used)%2==0 else 0x11
    a,b=data[:32],data[32:]
    return [x for ab in zip(a,b) for x in ab]+[x for ab in zip(parity(a),parity(b)) for x in ab]
def matrix(words,mask):
    m=[[False]*SIZE for _ in range(SIZE)];r=[[False]*SIZE for _ in range(SIZE)]
    def set_(x,y,v):
        if 0<=x<SIZE and 0<=y<SIZE:m[y][x]=bool(v);r[y][x]=True
    def finder(cx,cy):
        for dy in range(-4,5):
            for dx in range(-4,5):set_(cx+dx,cy+dy,max(abs(dx),abs(dy)) not in (2,4))
    def bit(v,i):return bool((v>>i)&1)
    for i in range(SIZE):
        set_(6,i,i%2==0);set_(i,6,i%2==0)
    for cx,cy in [(3,3),(SIZE-4,3),(3,SIZE-4)]:finder(cx,cy)
    for dy in range(-2,3):
        for dx in range(-2,3):set_(26+dx,26+dy,max(abs(dx),abs(dy))!=1)
    rem=mask
    for i in range(10):rem=(rem<<1)^(((rem>>9)&1)*0x537)
    fmt=((mask<<10)|rem)^0x5412
    for i in range(6):set_(8,i,bit(fmt,i))
    set_(8,7,bit(fmt,6));set_(8,8,bit(fmt,7));set_(7,8,bit(fmt,8))
    for i in range(9,15):set_(14-i,8,bit(fmt,i))
    for i in range(8):set_(SIZE-1-i,8,bit(fmt,i))
    for i in range(8,15):set_(8,SIZE-15+i,bit(fmt,i))
    set_(8,SIZE-8,True)
    def masked(x,y):
        return [(x+y)%2==0,y%2==0,x%3==0,(x+y)%3==0,(y//2+x//3)%2==0,
            x*y%2+x*y%3==0,(x*y%2+x*y%3)%2==0,((x+y)%2+x*y%3)%2==0][mask]
    pos=0;up=True;right=SIZE-1
    while right>=1:
        if right==6:right-=1
        for row in range(SIZE):
            y=SIZE-1-row if up else row
            for x in (right,right-1):
                if r[y][x]:continue
                value=pos<len(words)*8 and bit(words[pos//8],7-pos%8)
                m[y][x]=value^masked(x,y);pos+=1
        right-=2;up=not up
    assert pos==807
    return m

def hash_(m):return hashlib.sha256(bytes(x for row in m for x in row)).hexdigest()
if __name__=='__main__':
    for url in URLs:
        ref=qr.QRCode(4,qr.QRErrorCorrectLevel.M)
        ref.addData(qr.QR8bitByte(url))
        hashes=[]
        for mask in range(8):
            ref.makeImpl(False,mask)
            actual=matrix(encode(url),mask)
            assert actual==ref.modules,(url,mask)
            hashes.append(hash_(ref.modules))
        print(url,','.join(hashes),sep='\t')
    print('PASS: 32 matrices match independent ReportLab encoder, including maximum payload.')
