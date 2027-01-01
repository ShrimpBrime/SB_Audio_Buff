"""Direct numerical check of the existing SpectrumAnalyzer FFT/bin mapping
and PCM16 interpretation versus NumPy FFT. This is not C# execution."""
import math
import numpy as np

N=4096
POINTS=56
window=np.array([.5-.5*math.cos(2*math.pi*i/(N-1)) for i in range(N)])
bits=np.zeros(N,dtype=int)
for i in range(N):
    bits[i]=(bits[i>>1]>>1)|((i&1)*(N>>1))

def fft_port(samples):
    x=np.empty(N,dtype=complex)
    x[bits]=samples*window
    length=2
    while length<=N:
        half=length//2
        for block in range(0,N,length):
            a=x[block:block+half].copy()
            b=x[block+half:block+length]*np.exp(-2j*np.pi*np.arange(half)/length)
            x[block:block+half]=a+b
            x[block+half:block+length]=a-b
        length*=2
    ref=np.fft.fft(samples*window)
    np.testing.assert_allclose(x,ref,atol=1e-9)
    return x

def freq(i):
    return 31*(16000/31)**(i/(POINTS-1))

def bands(fft,rate):
    result=[]
    width=rate/N
    for i in range(POINTS):
        if freq(i)>=rate/2:
            result.append(-84.)
            continue
        first=max(1,math.ceil(freq(max(0,i-.5))/width))
        last=min(N//2-1,math.floor(freq(min(POINTS-1,i+.5))/width))
        if first>last:
            first=last=min(N//2-1,max(1,round(freq(i)/width)))
        peak=max(abs(fft[first:last+1]))*2/window.sum()
        result.append(max(-84,20*math.log10(peak)) if peak>0 else -84)
    return np.array(result)

for rate in (8000,44100,48000,96000):
    for channel in (0,1):
        frames=np.zeros((N,2),dtype='<i2')
        frames[:,channel]=np.rint(32767*.5*np.sin(2*np.pi*1000*np.arange(N)/rate)).astype('<i2')
        wire=frames.tobytes()
        samples=np.frombuffer(wire,dtype='<i2').reshape(N,2).astype(np.float64)/32768.
        peak=20*np.log10(np.abs(samples).max())
        assert abs(peak-20*math.log10(.5))<.3
        spectrum=np.maximum(*[bands(fft_port(samples[:,c]),rate) for c in (0,1)])
        high=int(spectrum.argmax())
        assert abs(math.log(freq(high)/1000))<.20
        assert spectrum[high]>peak-3
    print(f'{rate} Hz: stereo PCM and FFT match NumPy, peak {peak:.2f} dBFS')
print('PASS: PCM16 left/right, FFT and frequency bins.')
