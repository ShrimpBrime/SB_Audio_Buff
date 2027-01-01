"""Numerical reference check of the sender shelf design (not execution of C#).
TestPhoneDsp.cmd exercises the actual sender and PCM queue on Windows."""
import cmath
import math
import random

FREQUENCIES = (31,63,90,125,180,250,500,750,1000,2000,3000,4000,8000,12000,16000)
RATES = (8000, 44100, 48000, 96000)

def shelf(rate, hz, db):
    a = 10 ** (db / 40)
    w = 2 * math.pi * hz / rate
    c = math.cos(w)
    beta = math.sqrt(2 * a) * math.sin(w)
    a0 = a + 1 - (a - 1) * c + beta
    return (a * (a+1+(a-1)*c+beta)/a0,
            -2*a*(a-1+(a+1)*c)/a0,
            a*(a+1+(a-1)*c-beta)/a0,
            2*(a-1-(a+1)*c)/a0,
            (a+1-(a-1)*c-beta)/a0)

def chain(rate, gains, trim=0):
    level = 10 ** ((trim - max(0, max(gains)) + gains[0]) / 20)
    stages = []
    for i, (lo, hi) in enumerate(zip(FREQUENCIES, FREQUENCIES[1:])):
        fc = math.sqrt(lo * hi)
        if fc >= rate * 0.47: break
        if gains[i+1] != gains[i]:
            stages.append(shelf(rate, fc, gains[i+1]-gains[i]))
    return level, stages

def response(rate, gains, hz, trim=0):
    level, stages = chain(rate, gains, trim)
    z = cmath.exp(-2j*math.pi*hz/rate)
    for b0,b1,b2,a1,a2 in stages:
        level *= (b0+b1*z+b2*z*z)/(1+a1*z+a2*z*z)
    return 20*math.log10(abs(level))

for rate in RATES:
    for hz in (20, 500, rate*0.4):
        assert abs(response(rate, [12]*15, hz)) < 1e-10
        assert abs(response(rate, [-6]*15, hz, -3)+9) < 1e-10
    bass=[6,6,6,5,3,1]+[0]*9
    assert response(rate,bass,45)-response(rate,bass,2500)>4
    # Denominator roots for every extreme stage at every supported reference rate.
    for lo,hi in zip(FREQUENCIES,FREQUENCIES[1:]):
        fc=math.sqrt(lo*hi)
        if fc>=rate*.47: break
        for db in range(-36,37):
            _,_,_,a1,a2=shelf(rate,fc,db)
            delta=cmath.sqrt(a1*a1-4*a2)
            assert max(abs((-a1+delta)/2),abs((-a1-delta)/2))<1
assert response(48000, [0]*10+[1,4,6,6,6],14000)-response(48000,[0]*10+[1,4,6,6,6],250)>4

# Direct-form II stress, extreme alternating bands, full-scale input at reference rates.
rng=random.Random(140)
for rate in RATES:
    level, stages=chain(rate,[18 if i%2==0 else -12 for i in range(15)])
    states=[[0.,0.] for _ in stages]
    maximum=0
    for _ in range(rate//2):
        sample=rng.uniform(-1,1)
        for i,(b0,b1,b2,a1,a2) in enumerate(stages):
            z1,z2=states[i]
            output=b0*sample+z1
            states[i]=[b1*sample-a1*output+z2,b2*sample-a2*output]
            sample=output
        maximum=max(maximum,abs(level*sample))
        assert math.isfinite(sample) and maximum<10
    print(f'{rate} Hz stable, stress peak {maximum:.4f} FS before PCM quantization')
print('PASS: shelf pole stability, flat gain, trim, bass/treble shaping, extreme curve stress (Python reference).')
