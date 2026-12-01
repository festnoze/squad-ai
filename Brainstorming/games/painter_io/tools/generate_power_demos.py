from PIL import Image, ImageDraw, ImageFont
import argparse, math, subprocess, os, pathlib

# Diagrams, not gameplay recordings. This label is permanently visible on every frame.
W,H,FPS,N=480,270,20,80
OUT=pathlib.Path('Assets/Resources/PowerDemos'); OUT.mkdir(parents=True,exist_ok=True)
IDS=['Inertia','Coalescence','Propagation','ScorchedEarth','Conduction','ArcReach','KillInheritance','BoostBonus','ShieldBonus','SelfCross','Lasso','SparkSpeed','BorderRide','SeveredTerritory','BridgeBand','ConquestGoal','RoundDuration','CountryScale','BotDifficulty']
font=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',12)
big=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',23)
navy='#182440'; bg='#101a31'; coral='#fa735d'; teal='#38c6ba'; amber='#f4bf52'; pale='#e4f6f4'; grey='#556071'

def circle(d,x,y,r,col,outline=None,width=1):
 d.ellipse((x-r,y-r,x+r,y+r),fill=col,outline=outline,width=width)
def trail(d,points,color,width=5):
 if len(points)>1: d.line(points,fill=color,width=width,joint='curve')
def bead(d,x,y,col=coral):
 circle(d,x,y,9,col,pale,2); circle(d,x-2,y-3,2,pale)
def polygon(d,pts,col): d.polygon(pts,fill=col)
def frame(id,i):
 im=Image.new('RGB',(W,H),bg); d=ImageDraw.Draw(im)
 d.rounded_rectangle((8,8,W-9,H-9),radius=16,fill=navy,outline='#33415d',width=2)
 p=i/(N-1); phase=min(1,p/0.7); pause=p>0.7
 d.text((22,17),'ILLUSTRATION',font=font,fill='#b6c5d3')
 # Baseline stylised blobs / circles, meant as readable diagrams rather than footage.
 if id=='Inertia':
  d.rounded_rectangle((48,155,187,232),radius=36,fill=teal)
  pts=[]
  for j in range(int(35*phase)+1):
   a=math.pi*0.95*j/35; pts.append((185+125*math.sin(a),190-115*(1-math.cos(a))))
  trail(d,pts,coral,6); bead(d,*pts[-1])
 elif id=='Coalescence':
  d.rounded_rectangle((80,100,390,225),radius=45,fill=teal)
  # Neutral holes fill only after an uncut return; they do not vanish on their own.
  filled=phase>=0.75
  for x,y,r in [(168,142,14),(250,183,11),(316,143,10)]:
   if not filled: circle(d,x,y,r,navy)
  pts=[(104,145),(92,58),(358,58),(375,145)]
  t=min(1,phase/0.75)*(len(pts)-1); k=min(len(pts)-2,int(t)); f=t-k
  end=(pts[k][0]*(1-f)+pts[k+1][0]*f,pts[k][1]*(1-f)+pts[k+1][1]*f)
  if not filled: trail(d,pts[:k+1]+[end],teal,5)
  bead(d,*end,teal)
 elif id=='Propagation':
  r=53+48*phase; d.ellipse((240-r,138-r,240+r,138+r),fill=teal,outline=pale,width=3); bead(d,240,138)
 elif id=='ScorchedEarth':
  d.rounded_rectangle((42,112,190,216),radius=44,fill=teal)
  defeated=phase>=0.72
  d.rounded_rectangle((260,112,425,216),radius=44,fill='#493c3a' if defeated else coral,outline=coral if defeated else None,width=2)
  if defeated:
   for j in range(9): circle(d,279+j*14,165+18*math.sin(j*3),2,amber)
  else:
   trail(d,[(340,130),(340,62),(292,62)],coral,5); bead(d,292,62,coral)
   if phase>=0.38: circle(d,340-48*min(1,(phase-0.38)/0.34),62,7,amber,pale,2)
  attacker=220+120*min(1,phase/0.38)
  trail(d,[(185,150),(205,62),(attacker,62)],teal,5); bead(d,attacker,62,teal)
 elif id=='Conduction':
  d.rounded_rectangle((58,90,283,204),radius=42,fill=teal)
  # Fast on own territory, then distinctly slower after leaving it.
  x=74+209*(phase/0.45) if phase<0.45 else 283+85*(phase-0.45)/0.55
  if x>283: trail(d,[(283,147),(x,147)],teal,5)
  bead(d,x,147,teal)
  trail(d,[(max(60,x-35),147),(x-12,147)],pale if x<283 else grey,3)
 elif id=='ArcReach':
  d.rounded_rectangle((60,160,220,229),radius=34,fill=teal)
  trail(d,[(290,183),(340,125),(405,125)],coral,5); bead(d,405,125)
  x=164+phase*145; bead(d,x,166,teal)
  if phase>0.66: circle(d,x,166,26,None,amber,3)
 elif id=='KillInheritance':
  d.rounded_rectangle((52,90,211,214),radius=50,fill=teal)
  defeated=phase>=0.72
  color=teal if defeated else coral
  d.rounded_rectangle((270,90,428,214),radius=50,fill=color)
  if not defeated:
   trail(d,[(351,105),(351,52),(299,52)],coral,5); bead(d,299,52,coral)
   if phase>=0.38: circle(d,351-52*min(1,(phase-0.38)/0.34),52,7,amber,pale,2)
  else:
   trail(d,[(205,150),(235,75),(351,52),(351,105)],teal,9)
  attacker=220+131*min(1,phase/0.38)
  if not defeated: trail(d,[(205,150),(235,52),(attacker,52)],teal,5)
  bead(d,attacker,52,teal)
 elif id in ('BoostBonus','ShieldBonus'):
  d.rounded_rectangle((46,145,210,225),radius=38,fill=teal)
  x=100+phase*270; bead(d,x,151)
  if phase<0.48:
   circle(d,230,151,17,amber if id=='BoostBonus' else '#70bffd',pale,2)
   d.text((224,140),'+' if id=='ShieldBonus' else '»',font=big,fill=navy)
  elif id=='ShieldBonus': circle(d,x,151,21,None,'#8adaff',4)
  else: trail(d,[(x-42,151),(x-14,151)],amber,6)
 elif id in ('SelfCross','Lasso'):
  d.rounded_rectangle((35,160,140,225),radius=30,fill=teal)
  pts=[(120,187),(170,150),(260,150),(260,80),(175,80),(175,196),(330,196),(360,165)]
  n=phase*(len(pts)-1); k=min(len(pts)-2,int(n)); f=n-k
  end=(pts[k][0]*(1-f)+pts[k+1][0]*f,pts[k][1]*(1-f)+pts[k+1][1]*f)
  trail(d,pts[:k+1]+[end],coral,5)
  if phase>0.75 and id=='Lasso': d.rectangle((180,87,255,145),fill='#477b80')
  bead(d,*end)
 elif id=='SparkSpeed':
  d.rounded_rectangle((30,143,130,225),radius=35,fill=teal)
  pts=[(108,175),(205,175),(205,80),(350,80)]
  trail(d,pts,coral,5); bead(d,350,80)
  x=130+phase*75; circle(d,x,175,8,amber,pale,2)
 elif id=='BorderRide':
  d.line((52,216,430,216),fill=pale,width=5)
  d.rounded_rectangle((60,100,160,212),radius=32,fill=teal)
  x=145+60*phase if phase<0.3 else 163+227*(phase-0.3)/0.7
  trail(d,[(145,208),(x,208)],teal,5); bead(d,x,205,teal)
  if phase>0.3: trail(d,[(x-32,215),(x-10,215)],amber,3)
 elif id=='SeveredTerritory':
  d.rounded_rectangle((45,88,190,198),radius=48,fill=teal)
  d.rounded_rectangle((290,88,435,198),radius=48,fill=teal if phase<0.55 else grey)
  if phase<0.55: d.rectangle((181,127,300,158),fill=teal)
  else: d.rectangle((225,116,255,169),fill=coral)
  bead(d,110,140)
 elif id=='BridgeBand':
  d.rounded_rectangle((45,88,190,198),radius=48,fill=teal); d.rounded_rectangle((290,88,435,198),radius=48,fill=teal)
  thick=8+phase*24; d.rectangle((181,143-thick/2,300,143+thick/2),fill=teal)
  d.line((218,143-thick/2,218,143+thick/2),fill=amber,width=2)
 elif id=='ConquestGoal':
  d.rounded_rectangle((50,95,430,185),radius=20,fill=grey)
  d.rounded_rectangle((50,95,50+380*phase,185),radius=20,fill=teal)
  d.text((208,121),str(int(phase*100))+'%',font=big,fill=pale)
 elif id=='RoundDuration':
  circle(d,240,138,82,teal,pale,3); circle(d,240,138,68,navy)
  a=2*math.pi*phase-math.pi/2; d.line((240,138,240+52*math.cos(a),138+52*math.sin(a)),fill=pale,width=5)
  d.line((240,138,208,117),fill=amber,width=5); circle(d,240,138,5,pale)
 elif id=='CountryScale':
  scale=0.55+phase*0.45; pts=[(130,89),(210,65),(300,95),(365,82),(390,154),(330,193),(205,210),(120,167)]
  pts=[(240+(x-240)*scale,140+(y-140)*scale) for x,y in pts]; polygon(d,pts,teal); d.line(pts+[pts[0]],fill=pale,width=3); bead(d,240,138)
 elif id=='BotDifficulty':
  d.rounded_rectangle((40,160,151,226),radius=30,fill=teal)
  d.rounded_rectangle((325,54,442,120),radius=30,fill=coral)
  trail(d,[(145,190),(205,190),(205,105),(307,105)],teal,5)
  bead(d,205,190-phase*85,teal); bead(d,385-phase*75,91,coral)
  if phase>0.5: trail(d,[(350,91),(385-phase*75,91)],amber,3)
 return im

parser = argparse.ArgumentParser(description='Generate clearly labelled illustrative fallback videos.')
parser.add_argument('--force', action='store_true', help='Overwrite existing clips, including real gameplay recordings.')
parser.add_argument('--id', choices=IDS, help='Generate only this power.')
args = parser.parse_args()

for id in IDS:
 if args.id and id != args.id: continue
 out=str(OUT/(id+'.mp4'))
 if os.path.exists(out) and not args.force:
  print(f'{id}: already exists; skipped',flush=True)
  continue
 cmd=['ffmpeg','-loglevel','error','-y','-f','rawvideo','-vcodec','rawvideo','-pix_fmt','rgb24','-s',f'{W}x{H}','-r',str(FPS),'-i','-','-an','-c:v','libx264','-preset','veryfast','-crf','22','-pix_fmt','yuv420p','-profile:v','baseline','-level','3.0','-color_primaries','bt709','-color_trc','bt709','-colorspace','bt709','-movflags','+faststart',out]
 proc=subprocess.Popen(cmd,stdin=subprocess.PIPE)
 try:
  for i in range(N): proc.stdin.write(frame(id,i).tobytes())
 finally: proc.stdin.close()
 if proc.wait()!=0: raise RuntimeError(id)
 print(id,flush=True)
