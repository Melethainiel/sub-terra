import subprocess,sys
S=sys.argv[1]; out=sys.argv[2]
cut=[("lac",7.2),("but",4.8),("depart",2.4),("hud",4.8),("explo",4.8),("marche",7.2),("tuiles",2.4),("gardien",4.8),("pics",2.4),("cle2",2.4),("cle3",2.4),("interieur",2.4),("cle",4.8),("malediction",4.8),("eruption",4.8),("fuite",2.4),("engloutie",2.4),("sortie",4.8),("titre",9.6)]
off={"hud":18}
a=["ffmpeg","-y","-loglevel","error"]; f=[]; c=""
for i,(n,d) in enumerate(cut):
    a+=["-i",f"{S}/out/60/{n}.avi"]; k=round(d*60)
    x={"lac":",fade=t=in:d=1.4","sortie":",fade=t=out:st=4.45:d=0.35:color=white","titre":",fade=t=in:d=0.45:color=white,fade=t=out:st=8.5:d=1.1"}.get(n,"")
    f.append(f"[{i}:v]trim=start_frame={60+off.get(n,0)}:end_frame={60+off.get(n,0)+k},setpts=PTS-STARTPTS{x}[v{i}]")
    f.append(f"[{i}:a]atrim={1+off.get(n,0)/60}:{1+off.get(n,0)/60+d},asetpts=PTS-STARTPTS,aresample=48000,aformat=channel_layouts=stereo,afade=t=in:d=0.02,afade=t=out:st={d-.12}:d=0.12[a{i}]"); c+=f"[v{i}][a{i}]"
n=len(cut); T=sum(d for _,d in cut); r=S+"/game/resources/audio/ambience/"
a+=["-i",S+"/out/music.wav","-stream_loop","2","-i",r+"cave.ogg","-stream_loop","3","-i",r+"volcano.ogg"]
f.append(f"{c}concat=n={n}:v=1:a=1[v][sfx]")
f.append(f"[sfx]volume=1.1[s];[{n}:a]aresample=48000,volume=0.8[m];[{n+1}:a]aresample=48000,volume=0.5[c];[{n+2}:a]aresample=48000,volume='if(lt(t,52.8),0.18,if(lt(t,72),0.6,0.2))':eval=frame[w];[s][m][c][w]amix=4:normalize=0:duration=first,afade=t=out:st={T-1.6}:d=1.6,loudnorm=I=-15:TP=-1.5:LRA=14,aresample=48000[a];[v]format=yuv420p[vo]")
a+=["-filter_complex",";".join(f),"-map","[vo]","-map","[a]","-c:v","libx264","-preset","medium","-crf","19","-color_range","tv","-r","60","-c:a","aac","-b:a","256k","-movflags","+faststart","-t",str(T),out]
print(T,flush=True); subprocess.run(a,check=True)
