"""Original game cues synthesized with the Python standard library. CC0, no samples."""
import math, random, wave, struct
from pathlib import Path
out=Path(__file__).parent
rate=44100
def create(index,name,duration):
    rng=random.Random(9000+index)
    buf=bytearray()
    low=0.0
    for i in range(round(rate*duration)):
        t=i/rate
        noise=rng.uniform(-1,1)
        low=.83*low+.17*noise
        def sine(hz):return math.sin(t*math.tau*hz)
        if index==0:
            y=(.50*noise+.7*low)*math.exp(-t*32)+(.48*sine(142-280*t)+.9*low)*math.exp(-t*16)
        elif index==1:
            y=(1.05*low+.39*sine(104-170*t))*math.exp(-t*19)
        elif index==2:
            y=(.3*sine(643)+.16*sine(1048)+.11*sine(1775))*math.exp(-t*14)+.24*noise*math.exp(-t*65)
        else:
            y=(noise-low)*.15*math.sin(math.pi*t/duration)**3
        buf.extend(struct.pack('<h',round(23600*max(-1,min(1,y))*min(1,t*2000,(duration-t)*100))))
    with wave.open(str(out/(name+'.wav')),'wb') as file:
        file.setparams((1,2,rate,0,'NONE','not compressed'))
        file.writeframes(buf)
for i,(name,length) in enumerate([('shot',.42),('strike',.28),('block',.34),('dodge',.25)]):
    create(i,name,length)
