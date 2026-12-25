import sys,numpy as np
sys.path.insert(0,sys.argv[1]); import synth as s, wave
SR=s.SR; T=84.0; B=.6; BAR=2.4; END=81.6
rng=np.random.default_rng(5); N=s.samples(T)
buses={k:np.zeros(N) for k in("drum","low","pad","lead","bell","fx")}
def put(b,x,at,g=1.):
    i=s.samples(at); e=min(N,i+len(x)); buses[b][i:e]+=x[:e-i]*g
def nrm(x): return x/(np.abs(x).max()+1e-9)
def drum(f,d,n):
    t=np.arange(s.samples(d))/SR; ph=2*np.pi*np.cumsum(f*(1+1.2*np.exp(-t/.03)))/SR
    return nrm(np.sin(ph)*np.exp(-t/(d*.25))+n*s.band(s.noise(d,rng),150,2500)*np.exp(-t/.03)*.5)
taiko=drum(62,1.4,.8); tom=drum(105,.8,.9); boom=drum(38,3.6,1.2)
tick=nrm(s.band(s.noise(.12,rng),4000,11000)*s.envelope(.12,.001,.04)); 
def hz(m): return 440*2**((m-69)/12)
def string(m,d,h=14,cut=1500): return nrm(s.band(s.tone(d,hz(m),h)+s.tone(d,hz(m)*1.005,h),40,cut)*s.envelope(d,.006,d*.8,curve=3))
cache={}
def st(m,d,c): 
    k=(m,d,c)
    if k not in cache: cache[k]=string(m,d,14,c)
    return cache[k]
def padn(m,d,cut):
    x=sum(s.tone(d,hz(m)*r,10) for r in(1,1.004,.997)); t=np.linspace(0,1,len(x)); return nrm(s.band(x,60,cut))*np.minimum(1,t*6)*np.minimum(1,(1-t)*6)
def brass(m,d):
    x=s.tone(d,hz(m),18)+s.tone(d,hz(m)*1.006,18)+.6*s.tone(d,hz(m-12),12); t=np.arange(len(x))/SR
    return nrm(s.band(x,80,2300))*np.minimum(1,t/.07)*np.minimum(1,(d-t)/.15)
def riser(d): 
    x=s.noise(d,rng); t=np.linspace(0,1,len(x)); return nrm(s.band(x,500,7000)*t**3+.5*s.tone(d,110,8,glide=440)*t**3)
prog=[(45,(57,60,64)),(41,(57,60,65)),(38,(57,62,65)),(40,(56,59,64))]   # Am F Dm E
nb=int(round(END/BAR))
for b in range(nb):
    at=b*BAR; root,ch=prog[b%4]
    sec=0 if at<14.3 else 1 if at<33.5 else 2 if at<47.9 else 3 if at<57.5 else 4 if at<71.9 else 5
    if sec<5:
        for m in ch: put("pad",padn(m-(12 if sec==0 else 0),BAR+.5,{0:500,1:900,2:1100,3:700,4:1600}[sec]),at-.05 if at else 0,{0:.5,1:.4,2:.4,3:.5,4:.45}[sec])
        put("low",padn(root-12,BAR+.4,260),at,.7)
    if sec==0 and b>=3:
        put("drum",taiko,at,.45); put("drum",taiko,at+.3,.25)
    if sec in(1,2,4):
        step=.3 if sec==1 else .15; pat=[0,0,7,0,3,0,7,12] if sec==1 else [0,0,12,0,7,0,12,0,3,0,12,0,7,0,10,12]
        for i,o in enumerate(pat): put("low",st(root+o,step*1.6,1100 if sec==1 else 1900),at+i*step,(.5 if i%4==0 else .32)*(1.15 if sec==4 else 1))
        put("drum",taiko,at,.95); put("drum",tom,at+.9,.45); put("drum",taiko,at+1.2,.7); put("drum",tom,at+1.8,.5); put("drum",tom,at+2.1,.55)
        for i in range(8 if sec==1 else 16): put("drum",tick,at+i*(.3 if sec==1 else .15),.10 if i%2 else .16)
        if sec==4:
            for i in(3,6,10,13): put("drum",taiko,at+i*.15,.5)
# melody : climb in B, full brass in the escape
mel=[(0,69,1.2),(1.2,72,1.2),(2.4,77,1.8),(4.2,76,.6),(4.8,74,1.2),(6.,72,1.2),(7.2,71,2.4)]
for o,m,d in mel:
    put("lead",brass(m-12,d),24+o,.32)
for o,m,d in mel+[(9.6+a,m+(0 if a<2 else 0),d) for a,m,d in mel[:4]]:
    if 57.6+o<71.9: put("lead",brass(m,min(d,72-57.6-o)),57.6+o,.5); put("lead",brass(m-12,min(d,72-57.6-o)),57.6+o,.3)
for a,m in[(1.2,69),(4.8,76),(8.4,72),(12,64),(48,81),(49.2,76),(50.4,84),(51.6,88),(53.4,81),(72.6,81),(74.4,76),(76.2,72),(78,69)]: put("bell",nrm(s.bell(5,hz(m),decay=2.2,rng=rng)),a,.34)
for a in(14.4,33.6,38.4,40.8,43.2,45.6,57.6,62.4,64.8,67.2,72.0): put("drum",boom,a,1.15 if a in(14.4,57.6,72.0) else .8)
t=52.8; g=.6
while t<57.3: put("drum",taiko,t,.7); put("drum",taiko,t+.2,.35); t+=g*2 if t<55.2 else g
for a,d in((14.4,3),(33.6,1.8),(57.6,3.6),(72.0,1.8)): put("fx",riser(d),a-d,.45)
for m in(33,45,57,64,69): put("pad",padn(m,9.6,1500)*np.linspace(1,0,s.samples(9.6))**1.3,72.0,.75)
for m in(57,64,69): put("lead",brass(m,2.4)*np.linspace(1,0,s.samples(2.4)),72.0,.4)
amt=dict(drum=.8,low=.42,pad=.2,lead=.42,bell=.5,fx=.32); wet=dict(drum=.22,low=.12,pad=.4,lead=.4,bell=.55,fx=.3)
out=[]
for ch in range(2):
    y=np.zeros(N)
    for k,x in buses.items():
        x=np.roll(x,s.samples(.009)) if ch and k in("pad","bell","lead") else x
        y+=s.cave(x*amt[k],2.6,wet[k],darkness=4500,rng=np.random.default_rng(11+ch))[:N]
    out.append(y)
y=np.tanh(np.stack(out)*.9); y/=np.abs(y).max()/.9
i=s.samples(END-2.2); y[:,i:s.samples(END)]*=np.linspace(1,0,s.samples(END)-i)**1.2; y=y[:,:s.samples(END)]
w=wave.open(sys.argv[2],"wb"); w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((y.T*32767).astype(np.int16).tobytes()); w.close()
for a in range(0,81,6): print(a, round(20*np.log10(np.sqrt((y[:,a*SR:(a+6)*SR]**2).mean())),1), end=" | ")
