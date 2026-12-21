using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using System.Web.Script.Serialization;

public class Wave:Form{
 public class Frame{
 public double t{get;set;} public int seq{get;set;} public int rssi{get;set;} public int fc{get;set;} public double[] db{get;set;} public string status{get;set;}
 public double[] shape; public double diff;
 }
 List<Frame> data=new List<Frame>(), learn=new List<Frame>();
 HashSet<int> seqs=new HashSet<int>();
 double[] baseline;
 int count,errors,selected=-1;
 string status="準備中";
 bool resetTest,stopping,closing,test,restored,shot,exited;
 Process p;
 Stopwatch elapsed=new Stopwatch(),last=new Stopwatch(),exitWait=new Stopwatch();
 Timer tick=new Timer{Interval=100};
 Button go,reset;
 Color bg=Color.FromArgb(10,19,33),card=Color.FromArgb(17,33,52),dim=Color.FromArgb(165,187,209),white=Color.FromArgb(236,245,255),mint=Color.FromArgb(69,229,193),warm=Color.FromArgb(255,178,91),blue=Color.FromArgb(91,157,255);
 Button Btn(int x,string s,Action click){
 var b=new Button{Text=s,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(34,58,82),ForeColor=white,Font=new Font("Yu Gothic UI",10),Cursor=Cursors.Hand};
 b.FlatAppearance.BorderSize=0;b.Click+=delegate{click();};Controls.Add(b);b.Tag=x;return b;
 }
 void LayoutControls(){foreach(Button b in Controls)b.SetBounds((int)b.Tag*ClientSize.Width/1040,22*ClientSize.Height/720,124*ClientSize.Width/1040,38*ClientSize.Height/720);}
 Wave(bool check){
 test=check;Text="WaveScope CSI 2   •   airDK   /   wavepi";DoubleBuffered=true;ResizeRedraw=true;BackColor=bg;AutoScaleMode=AutoScaleMode.None;
 ClientSize=new Size(1040,720);MinimumSize=new Size(880,600);StartPosition=FormStartPosition.CenterScreen;
 Options();reset=Btn(750,"基準を再計測",delegate{ResetAnalysis();});
 go=Btn(886,"測定終了",delegate{if(exited)Start();else End();});
 Resize+=delegate{LayoutControls();};LayoutControls();
 MouseMove+=delegate(object o,MouseEventArgs e){int x=e.X*1040/ClientSize.Width,y=e.Y*720/ClientSize.Height;
 selected=x>=100&&x<984&&y>=238&&y<=419?(x-100)/17:-1;};
 MouseLeave+=delegate{selected=-1;};
 Shown+=delegate{Start();tick.Start();};
 FormClosing+=delegate(object o,FormClosingEventArgs e){if(!exited){e.Cancel=true;closing=true;End();}};
 tick.Tick+=delegate{Tick();};
 }
 void Post(Action a){try{BeginInvoke(a);}catch(InvalidOperationException){}}
 void Start(){
 replay=false;archive.Clear();ResetAnalysis();if(p!=null)p.Dispose();exited=restored=stopping=false;go.Enabled=true;reset.Enabled=false;go.Text="測定終了";
 data.Clear();seqs.Clear();learn.Clear();baseline=null;count=errors=0;status="SSH 接続中";elapsed.Restart();last.Restart();
 var proc=new Process();p=proc;
 proc.StartInfo=new ProcessStartInfo("ssh.exe","-4 -T -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=8 -o ServerAliveInterval=5 -o ServerAliveCountMax=2 toaru@wavepi.local sudo -n /usr/bin/python3 -I /opt/wavescope-csi/csi.py --live"){
 UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
 var js=new JavaScriptSerializer();
 proc.OutputDataReceived+=(o,e)=>{if(e.Data==null){Post(delegate{if(p==proc)Done();});return;}
 try{var f=js.Deserialize<Frame>(e.Data);Post(delegate{if(proc==p)Receive(f);});}
 catch{Post(delegate{errors++;});}};
 proc.ErrorDataReceived+=(o,e)=>{if(e.Data!=null&&test)System.IO.File.AppendAllText("csi-run.log",e.Data+Environment.NewLine);};
 try{proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();}catch{status="SSH 起動エラー";Done();}
 }
 void End(){
 if(replay){exited=true;go.Text="接続";status="再生終了";return;}if(stopping||exited)return;
 stopping=true;exitWait.Restart();status="標準 Wi-Fi に復帰中";go.Enabled=reset.Enabled=false;
 try{p.StandardInput.Close();}catch{}
 }
 void Done(){
 exited=true;go.Text="再接続";go.Enabled=true;reset.Enabled=false;
 if(restored)status="終了   /   標準 Wi-Fi 復帰済み";
 else if(status.StartsWith("SSH 接続")||status=="LIVE")status="SSH 切断   /   接続を確認";
 else if(stopping)status="復帰未確認";
 }
 void Receive(Frame f){
 if(f.status!=null){switch(f.status){
 case "loading":status="Nexmon 読み込み中";break;
 case "checking":status="airDK を確認中";break;
 case "waiting":status="CSI 受信待ち";break;
 case "restored":restored=true;break;
 case "busy":status="別の測定が実行中";break;
 case "missing":status="airDK 44ch 未検出";break;
 case "error":status="Pi 側の処理エラー";break;}return;}
 if(f.db==null||f.db.Length!=52||f.fc!=128||f.db.Any(x=>x<0||x>100||double.IsNaN(x))){errors++;return;}
 if(stopping)return;
 last.Restart();status="LIVE";count++;seqs.Add(f.seq);
 double mean=f.db.Average();f.shape=f.db.Select(v=>v-mean).ToArray();
 if(baseline==null){
 learn.Add(f);
 if(learn.Count>=40){
 baseline=Enumerable.Range(0,52).Select(i=>learn.Select(r=>r.shape[i]).OrderBy(x=>x).ElementAt(20)).ToArray();
 reset.Enabled=true;
 }}
 if(baseline!=null)f.diff=Math.Sqrt(f.shape.Select((x,i)=>Math.Pow(x-baseline[i],2)).Average());
 data.Add(f);data.RemoveAll(x=>x.t<f.t-41);archive.Add(f);archive.RemoveAll(x=>x.t<f.t-600);
 }
 void Tick(){ReplayTick();
 if(!exited&&stopping&&exitWait.Elapsed.TotalSeconds>30){try{p.Kill();}catch{}Done();}
 if(test&&!stopping&&!exited&&!resetTest&&count>=50){reset.PerformClick();resetTest=baseline==null;}
 if(test&&!stopping&&!exited&&(count>=565||elapsed.Elapsed.TotalSeconds>=86)){
 if(!shot){shot=true;using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save("csi2-preview.png",System.Drawing.Imaging.ImageFormat.Png);}}
 End();}
 if(exited&&(closing||test)){
 tick.Stop();if(test){
 System.IO.File.WriteAllText("csi2-result.txt",String.Format("{0} frames={1} seq={2} rejected={3} restored={4} elapsed={5:F2} RSSI={6} deltaMax={7:F2}",status+" "+a.why+" "+a.freq+"Hz "+a.votes+" votes",count,seqs.Count,errors,restored,data.Count>0?data.Last().t:0,data.Count>0?data.Last().rssi:0,data.Count>0?data.Max(r=>r.diff):0));
 Environment.ExitCode=restored&&resetTest&&seqs.Count>=320&&baseline!=null&&errors==0?0:2;}
 Close();return;}
 Invalidate();}
class Analysis {
 public string why="データ待ち";public int votes,idx; public double freq,motion,scale,peak;
 public bool ok;public double[] wave=new double[0],power=new double[91];
 static double[] Clean(double[] x){
 int n=x.Length;double m=x.Average(),c=(n-1)*.5,s=0,v=0;
 for(int i=0;i<n;i++){s+=(i-c)*(x[i]-m);v+=(i-c)*(i-c);}
 return x.Select((a,i)=>a-m-(i-c)*s/v).ToArray();}
 static double[] Spectrum(double[] x){
 int n=x.Length;var w=Clean(x);double norm=0;
 for(int i=0;i<n;i++){double h=.5-.5*Math.Cos(2*Math.PI*i/(n-1));norm+=h*w[i]*w[i];w[i]*=h;}
 double[] a=new double[91];if(norm<.0001)return a;
 for(int j=0;j<a.Length;j++){
 double step=2*Math.PI*(.1+j*.005)*.25,u=Math.Cos(step),v=Math.Sin(step),c=1,s=0,re=0,im=0;
 for(int i=0;i<n;i++){re+=w[i]*c;im+=w[i]*s;double r=c*u-s*v;s=s*u+c*v;c=r;}
 a[j]=4*(re*re+im*im)/((n-1)*norm);}
 return a;}
 static int Top(double[] p){return Array.IndexOf(p,p.Max());}
 public Analysis(List<Frame> frames){
 if(frames.Count<3)return;
 double end=frames.Last().t;
 int n=Math.Min(160,(int)Math.Floor((end-frames[0].t)*4));
 if(n<8)return;
 var bins=new List<Frame>[n];for(int i=0;i<n;i++)bins[i]=new List<Frame>();
 foreach(var f in frames){int i=n-1-(int)Math.Floor((end-f.t)*4);if(i>=0&&i<n)bins[i].Add(f);}
 double[][] rows=new double[n][];int missing=0,gap=0,maxGap=0;
 for(int i=0;i<n;i++){
 if(bins[i].Count==0){missing++;gap++;maxGap=Math.Max(maxGap,gap);continue;}
 rows[i]=Enumerable.Range(0,52).Select(k=>bins[i].Average(f=>f.shape[k])).ToArray();
 for(int j=1;j<=gap;j++)rows[i-j]=i<=gap?rows[i]:Enumerable.Range(0,52).Select(k=>rows[i][k]+(rows[i-gap-1][k]-rows[i][k])*j/(gap+1)).ToArray();
 gap=0;}
 var speed=new List<double>();
 for(int i=1;i<n;i++)speed.Add(Math.Sqrt(Enumerable.Range(0,52).Average(k=>Math.Pow(rows[i][k]-rows[i-1][k],2))));
 motion=speed.Skip(Math.Max(0,n-13)).Max();
 if(maxGap>4||missing>n*.16){why="受信間隔に空き";return;}
 var traces=Enumerable.Range(0,52).Select(k=>Clean(rows.Select(r=>r[k]).ToArray())).ToArray();
 var spec=traces.Select(Spectrum).ToArray();
 int[] tops=spec.Select(Top).ToArray();
 for(int i=0;i<91;i++)power[i]=spec.Select(p=>p[i]).OrderByDescending(z=>z).Take(8).Average();
 int best=Top(power);freq=.1+best*.005;peak=power[best];
 idx=Enumerable.Range(0,52).OrderByDescending(k=>spec[k][best]).First();
 for(int k=0;k<52;k++)if(Math.Abs(tops[k]-best)<=4&&spec[k][best]>.23)votes++;
 wave=traces[idx];scale=Math.Max(.15,wave.Max(z=>Math.Abs(z)));
 if(motion>=1.6)why="大きな変動";
 else if(n<160)why="測定中  "+(n/4)+" / 40 秒";
 else if(speed.Max()>=1.6)why="変動が収まるまで待機";
 else if(peak<.32||votes<4)why="共通の周期が弱い";
 else if(Enumerable.Range(0,91).Where(j=>Math.Abs(j-best)>8).Max(j=>power[j])>peak*.76)why="複数のピーク";
 else{
 for(int j=0;j<2;j++){
 var a=spec.Select((s,k)=>k).OrderByDescending(k=>spec[k][best]).Take(8).Select(k=>Spectrum(traces[k].Skip(j*80).Take(80).ToArray())).ToArray();
 var p=Enumerable.Range(0,91).Select(i=>a.Average(z=>z[i])).ToArray();
 if(Math.Abs(Top(p)-best)>7||p[best]<.18){why="前後 20 秒で不一致";return;}}
 ok=true;why="周期候補あり";}
 }
}
Analysis a=new Analysis(new List<Frame>());double next;bool detail=false,replay=false;int cursor;
Button view,save,play;List<Frame> archive=new List<Frame>(),source;
void ResetAnalysis(){data.Clear();learn.Clear();baseline=null;next=0;a=new Analysis(data);reset.Enabled=false;}
void Export(string file){
 var js=new JavaScriptSerializer();using(var w=new System.IO.StreamWriter(file))foreach(var f in archive)w.WriteLine(js.Serialize(new{f.t,f.seq,f.fc,f.rssi,f.db}));}
void Save(){
 using(var dlg=new SaveFileDialog{Filter="WaveScope CSI (*.jsonl)|*.jsonl",FileName="CSI-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".jsonl"}){
 if(dlg.ShowDialog()!=DialogResult.OK)return;
 try{Export(dlg.FileName);}
 catch(Exception e){MessageBox.Show(e.Message);}}}
List<Frame> Read(string name){
 var js=new JavaScriptSerializer();var r=new List<Frame>();
 foreach(var line in System.IO.File.ReadLines(name)){
 if(line.Length>6000||r.Count>=10000)throw new Exception("ファイルが大きすぎます");
 var f=js.Deserialize<Frame>(line);if(f.status!=null)continue;
 if(f.db==null||f.db.Length!=52||f.fc!=128||f.t<0||f.t>1e7||double.IsNaN(f.t)||f.db.Any(x=>x<0||x>100||double.IsNaN(x))||(r.Count>0&&r.Last().t>f.t))throw new Exception("データ形式を確認してください");
 r.Add(f);}
 if(r.Count==0)throw new Exception("測定値なし");return r;}
void Replay(string file){
 try{source=Read(file);}catch(Exception e){MessageBox.Show(e.Message);return;}
 stopping=false;ResetAnalysis();archive.Clear();seqs.Clear();count=cursor=errors=0;replay=true;exited=false;play.Enabled=false;go.Text="再生停止";status="再生中";elapsed.Restart();}
void Options(){
 view=Btn(280,"CSI 画面",delegate{detail=!detail;view.Text=detail?"微動解析":"CSI 画面";});
 save=Btn(412,"記録を保存",Save);
 play=Btn(544,"再生",delegate{using(var d=new OpenFileDialog{Filter="WaveScope CSI (*.jsonl)|*.jsonl"})if(d.ShowDialog()==DialogResult.OK)Replay(d.FileName);});
 play.Enabled=false;}
void ReplayTick(){
 if(replay&&!exited){double now=source[0].t+elapsed.Elapsed.TotalSeconds;
 while(cursor<source.Count&&source[cursor].t<=now)Receive(source[cursor++]);
 status="再生中";if(cursor>=source.Count)End();}
 play.Enabled=exited;save.Enabled=archive.Count>0;
 if(data.Count>0&&data.Last().t>=next){a=new Analysis(data);next=data.Last().t+1;}
}
void Micro(Graphics g){
 bool stale=last.Elapsed.TotalSeconds>3&&!exited;
 T(g,"WaveScope",26,14,28,white);T(g,"CSI 2",193,20,20,mint);
 T(g,"airDK   /   44 ch    •    "+status+"    /    "+count+" 件",28,59,14,dim);
 T(g,"保存は直近 10 分まで。測定終了後に再生できます。",605,63,14,dim);
 string[] labels={"周期候補   回 / 分","周波数   Hz","一致した信号","直近の変動   dB"};
 bool show=a.ok&&!stale;
 string[] values={show?(60*a.freq).ToString("F1"):"—",show?a.freq.ToString("F3"):"—",a.votes+" / 52",a.wave.Length>0?a.motion.ToString("F2"):"—"};
 for(int i=0;i<4;i++){int x=28+249*i;Box(g,card,x,93,237,83);T(g,labels[i],x+14,101,15,dim);T(g,values[i],x+12,123,29,i==0?mint:white);}
 Box(g,card,28,190,984,224);Box(g,card,28,428,984,221);
 T(g,"微動波形    /    直近 40 秒",46,202,18,white);
 T(g,stale?"受信待ち":a.why,420,204,17,show?mint:warm);
 if(a.wave.Length>0)T(g,"自動選択   k = "+(a.idx<26?a.idx-26:a.idx-25)+"    ± "+a.scale.ToString("F2")+" dB",748,206,14,dim);
 T(g,"共通する周期    /    周波数スペクトル",46,442,18,white);
 T(g,"強い 8 本の平均   •   0.10 ～ 0.55 Hz",723,446,14,dim);
 for(int j=0;j<3;j++){Box(g,Color.FromArgb(42,60,82),81,248+j*62,895,1);Box(g,Color.FromArgb(42,60,82),81,486+j*62,895,1);}
 for(int j=0;j<5;j++)T(g,j==4?"最新":(j*10-40)+"秒",64+j*223,378,14,dim);
 for(int j=0;j<=9;j++)T(g,(.1+j*.05).ToString("F2"),64+j*99,616,14,dim);
 T(g,"0",50,298,14,dim);T(g,"1",50,478,14,dim);T(g,"0",50,597,14,dim);
 if(a.wave.Length>0){
 g.SmoothingMode=SmoothingMode.AntiAlias;
 using(var pen=new Pen(mint,2))g.DrawLines(pen,a.wave.Select((z,i)=>new PointF(976-(a.wave.Length-1-i)*895f/159,310-(float)(z/a.scale*61))).ToArray());
 for(int i=0;i<91;i++){int h=(int)(123*Math.Min(1,a.power[i]));Box(g,show&&Math.Abs(.1+.005*i-a.freq)<.012?mint:blue,78+(int)(i*9.92),610-h,7,h);}
 }
 T(g,"呼吸を含む電波の周期を探します。表示値は医療用の呼吸数ではありません。",28,660,15,dim);
 T(g,"波形は自動拡大。大きな変動や欠測がある場合は周期の表示を保留します。",28,688,14,dim);
}
int Offline(string file){
 var logs=new List<string>();
 foreach(double hz in new[]{0,.167,.20,.25,.333,.4}){
 var fs=Enumerable.Range(0,420).Select(i=>new Frame{t=i*.1,shape=Enumerable.Range(0,52).Select(k=>Math.Sin(k*.3)*.4*Math.Sin(2*Math.PI*hz*i*.1)).ToArray()}).ToList();
 var v=new Analysis(fs);logs.Add("synthetic "+hz+" "+v.why+" "+v.freq);
 if(hz==0?v.ok:(!v.ok||Math.Abs(v.freq-hz)>.006))return 3;
 for(int i=280;i<330;i++)fs[i].shape[0]+=40;
 if(new Analysis(fs).ok)return 4;
 if(new Analysis(fs.Where(x=>x.t<12||x.t>17).ToList()).ok)return 5;
 }
 var all=Read(file);int accepted=0,total=0;
 foreach(var f in all){Receive(f);
 if(f.t<40||f.t<next)continue;next=f.t+2;a=new Analysis(data);total++;if(a.ok)accepted++;
 logs.Add(f.t+" "+a.why+" votes="+a.votes+" peak="+a.freq+" height="+a.peak.ToString("F2"));}
 Export("roundtrip.jsonl");Replay("roundtrip.jsonl");ReplayTick();if(count<1||source.Count!=all.Count)return 6;
 logs.Add("pass "+accepted+" / "+total);System.IO.File.WriteAllLines("offline.txt",logs);return 0;}
 void T(Graphics g,string s,float x,float y,float size,Color c){using(var font=new Font("Yu Gothic UI",size,GraphicsUnit.Pixel))using(var b=new SolidBrush(c))g.DrawString(s,font,b,x,y);}
 void Box(Graphics g,Color c,int x,int y,int w,int h){using(var b=new SolidBrush(c))g.FillRectangle(b,x,y,w,h);}
 Color Heat(double v){double a=Math.Min(1,Math.Sqrt(Math.Abs(v)/6));Color p=v<0?blue:warm;return Color.FromArgb((int)(29+a*(p.R-29)),(int)(49+a*(p.G-49)),(int)(72+a*(p.B-72)));}
 protected override void OnPaint(PaintEventArgs e){
 base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(ClientSize.Width/1040f,ClientSize.Height/720f);
 if(!detail){Micro(g);return;}var f=data.LastOrDefault();bool stale=!exited&&!stopping&&last.Elapsed.TotalSeconds>3;
 T(g,"WaveScope",26,13,29,white);T(g,"CSI",195,18,23,mint);
 T(g,"airDK     /     5 GHz     /     Ch 44     /     20 MHz     /     52 tones",28,54,15,dim);
 T(g,stale&&status=="LIVE"?"更新停止":status,450,62,14,status=="LIVE"&&!stale?mint:warm);
 var recent=f==null?new Frame[0]:data.Where(x=>x.t>=f.t-5).ToArray();
 double hz=recent.Length>1?(recent.Length-1)/Math.Max(.001,recent.Last().t-recent.First().t):0;
 string[] labels={"CSI 受信数","受信頻度   / 秒","RSSI   dBm","基準からの変化   dB"};
 string[] values={count.ToString("N0"),f==null||stale?"—":hz.ToString("F1"),f==null||stale?"—":f.rssi.ToString(),baseline==null?learn.Count+" / 40":stale?"—":f.diff.ToString("F2")};
 for(int i=0;i<4;i++){int x=28+249*i;Box(g,card,x,90,237,82);T(g,labels[i],x+14,100,15,dim);T(g,values[i],x+12,120,30,i==3?mint:white);}
 Box(g,card,28,187,984,251);Box(g,card,28,453,984,209);
 T(g,"サブキャリア別の相対振幅",46,198,18,white);
 T(g,"● 現在",746,199,15,mint);T(g,"● 基準",855,199,15,blue);
 for(int j=-20;j<=20;j+=10){int y=319-j*4;Box(g,Color.FromArgb(39,61,83),100,y,884,1);T(g,j.ToString(),53,y-10,14,dim);}
 T(g,"dB",49,222,12,dim);
 for(int j=0;j<52;j++){int tone=j<26?j-26:j-25;if(j==0||j==51||(tone%5==0&&Math.Abs(tone)<25))T(g,tone.ToString(),96+j*17,402,13,dim);}
 T(g,"基準との差   /   直近 30 秒",46,465,18,white);
 T(g,"−6 dB",703,467,14,blue);T(g,"0",814,467,14,dim);T(g,"+6 dB",914,467,14,warm);
 T(g,"+26",48,497,13,dim);T(g,"−26",48,600,13,dim);
 for(int j=0;j<6;j++)T(g,(j*5-30)+"秒",89+j*147,627,13,dim);T(g,"最新",953,627,13,dim);
 T(g,"各フレームの平均を除いた振幅です。基準は最初の 40 件の中央値。人の動き以外でも変化します。",28,680,15,dim);
 if(f==null){T(g,"受信データなし",431,305,19,dim);return;}
 if(baseline!=null){
 var cache=new Dictionary<int,SolidBrush>();
 foreach(var r in data){
 if(r.t<f.t-30||r.t<learn.Last().t)continue;
 int x=980-(int)((f.t-r.t)*29.3);
 for(int j=0;j<52;j++){int v=(int)Math.Round(Math.Max(-6,Math.Min(6,r.shape[j]-baseline[j]))*10);
 if(!cache.ContainsKey(v))cache[v]=new SolidBrush(Heat(v/10.0));
 g.FillRectangle(cache[v],x,499+(51-j)*2.3f,4,2.5f);}}
 foreach(var b in cache.Values)b.Dispose();}
 g.SmoothingMode=SmoothingMode.AntiAlias;
 foreach(var a in new[]{baseline,f.shape}){
 if(a==null)continue;
 using(var pen=new Pen(a==baseline?blue:mint,a==baseline?2:2.6f)){
 for(int k=0;k<2;k++)g.DrawLines(pen,Enumerable.Range(k*26,26).Select(i=>new PointF(108+17*i,319-(float)Math.Max(-20,Math.Min(20,a[i]))*4)).ToArray());}}
 if(selected>=0){int x=108+17*selected;g.DrawLine(Pens.SlateGray,x,239,x,399);T(g,String.Format("k = {0}    {1:F2} dB",selected<26?selected-26:selected-25,f.shape[selected]),422,200,15,mint);}
 }
 [STAThread]static int Main(string[] args){Application.EnableVisualStyles();var app=new Wave(args.Contains("--test"));if(args.Length==2&&args[0]=="--offline")return app.Offline(args[1]);if(app.test){app.Opacity=0;app.ShowInTaskbar=false;}Application.Run(app);return Environment.ExitCode;}
}
