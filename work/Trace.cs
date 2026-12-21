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
 List<Frame> data=new List<Frame>();
 HashSet<int> seqs=new HashSet<int>();
 double[] axis;
 int count,errors;
 string status="準備中";
 bool stopping,closing,test,restored,exited;
 Process p;
 Stopwatch elapsed=new Stopwatch(),last=new Stopwatch(),exitWait=new Stopwatch();
 Timer tick=new Timer{Interval=100};
 Button go;
 Color bg=Color.FromArgb(10,19,33),card=Color.FromArgb(17,33,52),dim=Color.FromArgb(165,187,209),white=Color.FromArgb(236,245,255),mint=Color.FromArgb(69,229,193),warm=Color.FromArgb(255,178,91),blue=Color.FromArgb(91,157,255);
 bool manual,locked,offline;double range=8;List<double> marks=new List<double>();
 string input;
 Wave(bool check,string file){
 test=check;input=file;Text="WaveScope   /   CSI 微動波形     •     Space で軸・倍率固定     M で目印     ホイールで倍率     Esc で終了";
 DoubleBuffered=true;ResizeRedraw=true;BackColor=bg;AutoScaleMode=AutoScaleMode.None;
 ClientSize=new Size(1040,460);MinimumSize=new Size(640,310);StartPosition=FormStartPosition.CenterScreen;
 go=new Button();KeyPreview=true;
 KeyDown+=delegate(object o,KeyEventArgs e){
 if(e.KeyCode==Keys.Escape)Close();
 if(e.KeyCode==Keys.M&&data.Count>0)marks.Add(data.Last().t);
 if(e.KeyCode==Keys.Space&&!offline&&axis!=null){
 locked=!locked;if(!locked){manual=false;Fit();}else center+=slope*(data.Last().t-mid);}};
 MouseWheel+=delegate(object o,MouseEventArgs e){manual=true;range=Math.Max(.5,Math.Min(256,range*(e.Delta>0?.8:1.25)));};
 Shown+=delegate{if(file==null)Start();else OpenFile();tick.Start();};
 FormClosing+=delegate(object o,FormClosingEventArgs e){if(!exited){e.Cancel=true;closing=true;End();}};
 tick.Tick+=delegate{Tick();};}
 void Post(Action a){try{BeginInvoke(a);}catch(InvalidOperationException){}}
 void Start(){
 if(p!=null)p.Dispose();exited=restored=stopping=false;go.Enabled=true;go.Text="測定終了";
 data.Clear();seqs.Clear();axis=null;count=errors=0;status="SSH 接続中";elapsed.Restart();last.Restart();
 var proc=new Process();p=proc;
 proc.StartInfo=new ProcessStartInfo("ssh.exe","-4 -T -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=8 -o ServerAliveInterval=5 -o ServerAliveCountMax=2 toaru@wavepi.local sudo -n /usr/bin/python3 -I /opt/wavescope-csi/csi.py --live"){
 UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
 var js=new JavaScriptSerializer();
 proc.OutputDataReceived+=(o,e)=>{if(e.Data==null){Post(delegate{if(p==proc)Done();});return;}
 try{var f=js.Deserialize<Frame>(e.Data);Post(delegate{if(proc==p)Receive(f);});}
 catch{Post(delegate{errors++;});}};
 proc.ErrorDataReceived+=(o,e)=>{if(e.Data!=null&&test)System.IO.File.AppendAllText("trace-run.log",e.Data+Environment.NewLine);};
 try{proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();}catch{status="SSH 起動エラー";Done();}
 }
 void End(){
 if(stopping||exited)return;
 stopping=true;exitWait.Restart();status="標準 Wi-Fi に復帰中";go.Enabled=false;
 try{p.StandardInput.Close();}catch{}
 }
 void Done(){
 exited=true;go.Text="再接続";go.Enabled=true;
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
 data.Add(f);data.RemoveAll(z=>z.t<f.t-50);
 if(offline)return;
 if(locked)f.diff=Dot(axis,f.shape)-center;
 else if(data.Count>=12&&(axis==null||count%5==0))Fit();
 else if(axis!=null)f.diff=Dot(axis,f.shape)-center-slope*(f.t-mid);
 }
 double center,mid,slope;
 static double Dot(double[] x,double[] y){double v=0;for(int i=0;i<x.Length;i++)v+=x[i]*y[i];return v;}
 void Fit(){
 int n=data.Count;if(n<12)return;
 mid=data.Average(f=>f.t);double ss=data.Sum(f=>(f.t-mid)*(f.t-mid));if(ss<.01)return;
 var means=new double[52];var slopes=new double[52];
 foreach(var f in data)for(int j=0;j<52;j++){means[j]+=f.shape[j]/n;slopes[j]+=f.shape[j]*(f.t-mid)/ss;}
 var mat=new double[52][];for(int j=0;j<52;j++)mat[j]=new double[52];
 var a=new double[52];
 foreach(var f in data){
 for(int j=0;j<52;j++)a[j]=f.shape[j]-means[j]-(f.t-mid)*slopes[j];
 for(int j=0;j<52;j++)for(int k=0;k<52;k++)mat[j][k]+=a[j]*a[k];}
 double[] v=Enumerable.Range(0,52).Select(i=>-Math.Cos(1.9*i)).ToArray();
 for(int it=0;it<100;it++){
 var w=mat.Select(r=>Dot(r,v)).ToArray();double length=Math.Sqrt(Dot(w,w));if(length<1e-10){axis=null;return;}
 for(int j=0;j<52;j++)w[j]/=length;
 bool converged=Dot(w,v)>.999999999;v=w;if(converged)break;}
 if(axis!=null&&Dot(v,axis)<0)for(int j=0;j<52;j++)v[j]*=-1;
 axis=v;center=Dot(v,means);slope=Dot(v,slopes);
 foreach(var f in data)f.diff=Dot(axis,f.shape)-center-(f.t-mid)*slope;
 }
 void OpenFile(){
 offline=exited=true;
 try{var js=new JavaScriptSerializer();foreach(string line in System.IO.File.ReadLines(input)){
 if(line.Length>6000||count>12000)throw new Exception();
 var f=js.Deserialize<Frame>(line);if(f.status==null)Receive(f);}
 Fit();status="記録  /  最後の 50 秒";
 if(test){System.IO.File.WriteAllLines("trace.csv",data.Select(f=>f.t+","+f.diff));Snapshot("trace-file.png");}
 }catch{status="記録の読み込みエラー";Environment.ExitCode=2;}}
 void Snapshot(string file){using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(file,System.Drawing.Imaging.ImageFormat.Png);}}
 void Tick(){
 if(stopping&&!exited&&exitWait.Elapsed.TotalSeconds>30){try{p.Kill();}catch{}Done();}
 if(test&&!offline&&!stopping&&!exited&&(count>=505||elapsed.Elapsed.TotalSeconds>83)){Snapshot("trace-live.png");End();}
 if(exited&&(closing||test)){
 tick.Stop();if(test&&!offline){
 System.IO.File.WriteAllText("trace-result.txt",status+" count="+count+" errors="+errors+" restored="+restored+" duration="+(data.Count>0?data.Last().t:0));
 Environment.ExitCode=restored&&count>=480&&axis!=null&&errors==0?0:2;}
 Close();return;}Invalidate();}
 void TextAt(Graphics g,string s,float x,float y,Color c){using(var font=new Font("Yu Gothic UI",15,GraphicsUnit.Pixel))using(var b=new SolidBrush(c))g.DrawString(s,font,b,x,y);}
 protected override void OnPaint(PaintEventArgs e){
 base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(ClientSize.Width/1040f,ClientSize.Height/460f);g.SmoothingMode=SmoothingMode.AntiAlias;
 bool stale=!offline&&last.Elapsed.TotalSeconds>2;
 if(!locked&&!manual&&axis!=null&&data.Count>0){double need=Math.Max(.5,1.1*data.Max(f=>Math.Abs(f.diff)));if(need>range||need<range*.64)range=Math.Pow(2,Math.Ceiling(Math.Log(need,2)));}
 string label=stale&&status=="LIVE"?"受信待ち":status;
 TextAt(g,"airDK    /    "+label,23,14,label=="LIVE"?mint:dim);
 TextAt(g,(locked?"軸固定":"第 1 主成分")+"     ± "+range.ToString("0.##")+"    /    50 秒",775,14,dim);
 double end=data.Count==0?0:data.Last().t;
 using(var pen=new Pen(Color.FromArgb(34,55,75))){
 for(int j=0;j<=10;j++){int x=30+j*98;g.DrawLine(pen,x,53,x,410);TextAt(g,offline?(end-50+5*j).ToString("0.0"):(j==10?"最新":(5*j-50)+"s"),x-16,421,dim);}
 for(int j=0;j<=4;j++)g.DrawLine(pen,30,53+89*j,1010,53+89*j);}
 g.DrawLine(Pens.SlateGray,30,231,1010,231);
 if(axis==null){TextAt(g,data.Count>0?"波形を計算中":label,405,185,white);return;}
 double cursor=end+((offline||exited)?0:Math.Min(50,last.Elapsed.TotalSeconds));
 g.SetClip(new Rectangle(29,52,983,359));
 foreach(var mark in marks){float x=(float)(1010-(cursor-mark)*19.6);g.DrawLine(Pens.Orange,x,53,x,410);}
 PointF? prev=null;bool clip=false;
 using(var p=new Pen(mint,2.1f))foreach(var f in data){
 var pt=new PointF((float)(1010-(cursor-f.t)*19.6),(float)(231-178*f.diff/range));
 if(Math.Abs(f.diff)>range)clip=true;
 if(prev.HasValue&&pt.X-prev.Value.X<10)g.DrawLine(p,prev.Value,pt);prev=pt;}
 g.ResetClip();if(clip)TextAt(g,"表示範囲外あり   ホイールで縮小",398,14,warm);
 }
 [STAThread]static int Main(string[] args){Application.EnableVisualStyles();var app=new Wave(args.Contains("--test"),args.FirstOrDefault(z=>z.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase)));if(app.test){app.Opacity=0;app.ShowInTaskbar=false;}Application.Run(app);return Environment.ExitCode;}
}
