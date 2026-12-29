import sys,numpy as np
sys.dont_write_bytecode=True
sys.path.insert(0,sys.argv[1]); import synth as s, wave
SR=s.SR; T=84.0; B=.6; BAR=2.4; END=81.6
rng=np.random.default_rng(5); N=s.samples(T)
buses={k:np.zeros(N) for k in("drum","low","pad","lead","horn","fx")}
def put(b,x,at,g=1.):
    i=s.samples(at); e=min(N,i+len(x)); buses[b][i:e]+=x[:e-i]*g
def nrm(x): return x/(np.abs(x).max()+1e-9)
def drum(f,d,n):
    t=np.arange(s.samples(d))/SR; ph=2*np.pi*np.cumsum(f*(1+1.2*np.exp(-t/.03)))/SR
    return nrm(np.sin(ph)*np.exp(-t/(d*.25))+n*s.band(s.noise(d,rng),150,2500)*np.exp(-t/.03)*.5)
taiko=drum(62,1.4,.8); tom=drum(105,.8,.9); boom=drum(38,3.6,1.2)

def hz(m): return 440*2**((m-69)/12)
# no plucked notes anywhere: quick ones in a row make a music box, however low they are
def rock(f): return nrm(s.band(s.noise(.16,rng),f,f*3)*s.envelope(.16,.002,.03))
rocks=[rock(f) for f in(260,340,430)]
def padn(m,d,cut):
    x=sum(s.tone(d,hz(m)*r,10) for r in(1,1.004,.997)); t=np.linspace(0,1,len(x)); return nrm(s.band(x,60,cut))*np.minimum(1,t*6)*np.minimum(1,(1-t)*6)
def brass(m,d):
    x=s.tone(d,hz(m),12)+s.tone(d,hz(m)*1.006,12); t=np.arange(len(x))/SR
    x=nrm(s.band(x,50,480))+.12*nrm(s.band(s.noise(d,rng),150,600))
    return x*np.minimum(1,t/.25)*np.minimum(1,(d-t)/.4)
def riser(d): 
    x=s.noise(d,rng); t=np.linspace(0,1,len(x)); return nrm(s.band(x,500,7000)*t**3+.5*nrm(s.band(s.noise(d,rng),60,300))*t**3)
prog=[(45,(57,60,64)),(41,(57,60,65)),(38,(57,62,65)),(40,(56,59,64))]   # Am F Dm E
nb=int(round(END/BAR))
for b in range(nb):
    at=b*BAR; root,ch=prog[b%4]
    sec=0 if at<14.3 else 1 if at<33.5 else 2 if at<47.9 else 3 if at<57.5 else 4 if at<71.9 else 5
    if sec<5:
        for m in ch: put("pad",padn(m-12,BAR+.5,{0:400,1:450,2:500,3:400,4:550}[sec]),at-.05 if at else 0,{0:.5,1:.4,2:.4,3:.5,4:.45}[sec])
        put("low",padn(root-12,BAR+.4,260),at,.7)
    if sec==0 and b>=3:
        put("drum",taiko,at,.45); put("drum",taiko,at+.3,.25)
    if sec in(1,2,4):
        step=.3 if sec==1 else .15
        for i in range(int(BAR/step+.5)):
            if i%4: put("drum",rocks[(i*5+b)%3],at+i*step,(.2 if i%2 else .32)*(1.2 if sec==4 else 1))
        put("drum",taiko,at,.95); put("drum",tom,at+.9,.45); put("drum",taiko,at+1.2,.7); put("drum",tom,at+1.8,.5); put("drum",tom,at+2.1,.55)
        if sec==4:
            for i in(3,6,10,13): put("drum",taiko,at+i*.15,.5)
# low brass on the roots, held: it pushes, it does not sing
for b in range(nb):
    at=b*BAR; root=prog[b%4][0]
    if 24<=at<33.5: put("lead",brass(root-12,BAR+.2),at,.6)
    if 57.5<at<71.9: put("lead",brass(root-12,BAR+.2),at,1.); put("lead",brass(root-5,BAR+.2),at,.6)
# long horns down the gallery where it breathes: no bells
for a,m,d in[(1.2,45,4.2),(6,41,4),(10.8,40,3.4),(48,45,2.6),(50.4,48,2.4),(74.4,45,4)]: put("horn",nrm(s.horn(d,hz(m),rng)),a,.5)
for a in(14.4,33.6,38.4,40.8,43.2,45.6,57.6,62.4,64.8,67.2,72.0): put("drum",boom,a,1.15 if a in(14.4,57.6,72.0) else .8)
t=52.8; g=.6
while t<57.3: put("drum",taiko,t,.7); put("drum",taiko,t+.2,.35); t+=g*2 if t<55.2 else g
for a,d in((14.4,3),(33.6,1.8),(57.6,3.6),(72.0,1.8)): put("fx",riser(d),a-d,.45)
for m in(33,40,45,52): put("pad",padn(m,9.6,450)*np.linspace(1,0,s.samples(9.6))**1.3,72.0,.75)
for m in(33,40): put("lead",brass(m,2.4)*np.linspace(1,0,s.samples(2.4)),72.0,.4)
amt=dict(drum=.8,low=.42,pad=.2,lead=.42,horn=.5,fx=.32); wet=dict(drum=.22,low=.12,pad=.4,lead=.4,horn=.55,fx=.3)
out=[]
for ch in range(2):
    y=np.zeros(N)
    for k,x in buses.items():
        x=np.roll(x,s.samples(.009)) if ch and k in("pad","horn","lead") else x
        y+=s.cave(x*amt[k],2.6,wet[k],darkness=4500,rng=np.random.default_rng(11+ch))[:N]
    out.append(y)
y=np.tanh(np.stack(out)*.9); y/=np.abs(y).max()/.9
i=s.samples(END-2.2); y[:,i:s.samples(END)]*=np.linspace(1,0,s.samples(END)-i)**1.2; y=y[:,:s.samples(END)]
w=wave.open(sys.argv[2],"wb"); w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((y.T*32767).astype(np.int16).tobytes()); w.close()
for a in range(0,81,6): print(a, round(20*np.log10(np.sqrt((y[:,a*SR:(a+6)*SR]**2).mean())),1), end=" | ")
