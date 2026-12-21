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
 public double[] shape; public double[] pc=new double[5];
 }
 List<Frame> data=new List<Frame>();
 HashSet<int> seqs=new HashSet<int>();
 double[][] axis; double[] pct=new double[5], ranges={8,8,8,8,8}; bool common; double zoom=1;
 int count,errors;
 string status="準備中";
 bool stopping,closing,test,restored,exited;
 Process p;
 Stopwatch elapsed=new Stopwatch(),last=new Stopwatch(),exitWait=new Stopwatch();
 Timer tick=new Timer{Interval=100};
 Button go;
 Color bg=Color.FromArgb(10,19,33),card=Color.FromArgb(17,33,52),dim=Color.FromArgb(165,187,209),white=Color.FromArgb(236,245,255),mint=Color.FromArgb(69,229,193),warm=Color.FromArgb(255,178,91),blue=Color.FromArgb(91,157,255);
 bool locked,offline;List<double> marks=new List<double>();
 string input;
 Wave(bool check,string file){
 test=check;input=file;Text="WaveScope Five   /   CSI 主成分     •     Space で軸・倍率固定     M で目印     ホイールで倍率     Esc で終了";
 DoubleBuffered=true;ResizeRedraw=true;BackColor=bg;AutoScaleMode=AutoScaleMode.None;
 ClientSize=new Size(1060,746);MinimumSize=new Size(780,550);StartPosition=FormStartPosition.CenterScreen;
 go=new Button();KeyPreview=true;
 KeyDown+=delegate(object o,KeyEventArgs e){
 if(e.KeyCode==Keys.Escape)Close();
 if(e.KeyCode==Keys.M&&data.Count>0)marks.Add(data.Last().t);
 if(e.KeyCode==Keys.C)common=!common;
 if(e.KeyCode==Keys.Space&&!offline&&axis!=null){
 locked=!locked;if(!locked)Fit();else {for(int k=0;k<5;k++)center[k]+=slope[k]*(data.Last().t-mid);marks.Add(data.Last().t);}}};
 MouseWheel+=delegate(object o,MouseEventArgs e){zoom=Math.Max(.125,Math.Min(16,zoom*(e.Delta>0?.8:1.25)));};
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
 proc.ErrorDataReceived+=(o,e)=>{if(e.Data!=null&&test)System.IO.File.AppendAllText("five-run.log",e.Data+Environment.NewLine);};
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
 if(locked)Project(f);
 else if(data.Count>=12&&(axis==null||count%5==0))Fit();
 else if(axis!=null)Project(f);
 }
 double mid;double[] center=new double[5],slope=new double[5];
 void Project(Frame f){for(int k=0;k<5;k++)f.pc[k]=Dot(axis[k],f.shape)-center[k]-(locked?0:slope[k]*(f.t-mid));}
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
 // Symmetric Jacobi rotations on the scatter matrix. Columns of V are eigenvectors.
 var V=new double[52,52];double total=0;
 for(int i=0;i<52;i++){V[i,i]=1;total+=mat[i][i];}
 if(total<1e-10){axis=null;return;}
 for(int iter=0;iter<40;iter++){
 bool done=true;
 for(int i=0;i<51;i++)for(int j=i+1;j<52;j++){
 double b=mat[i][j];if(Math.Abs(b)<total*1e-12)continue;
 done=false;double tau=(mat[j][j]-mat[i][i])/(2*b);
 double r=(tau>=0?1:-1)/(Math.Abs(tau)+Math.Sqrt(1+tau*tau)),c=1/Math.Sqrt(1+r*r),sn=r*c;
 mat[i][i]-=r*b;mat[j][j]+=r*b;mat[i][j]=mat[j][i]=0;
 for(int h=0;h<52;h++){
 double x=V[h,i],y=V[h,j];V[h,i]=c*x-sn*y;V[h,j]=sn*x+c*y;
 if(h==i||h==j)continue;
 x=mat[h][i];y=mat[h][j];
 mat[h][i]=mat[i][h]=c*x-sn*y;mat[h][j]=mat[j][h]=sn*x+c*y;
 }}
 if(done)break;}
 var order=Enumerable.Range(0,52).OrderByDescending(i=>mat[i][i]).ToArray();
 var prev=axis;axis=new double[5][];
 for(int k=0;k<5;k++){
 int col=order[k];var v=Enumerable.Range(0,52).Select(i=>V[i,col]).ToArray();
 if(prev!=null&&Dot(prev[k],v)<0)for(int j=0;j<52;j++)v[j]*=-1;
 axis[k]=v;pct[k]=100*Math.Max(0,mat[col][col])/total;
 center[k]=Dot(v,means);slope[k]=Dot(v,slopes);}
 foreach(var f in data)Project(f);
 for(int k=0;k<5;k++){
 double need=Math.Max(.0625,data.Max(f=>Math.Abs(f.pc[k]))*1.06);
 if(need>ranges[k]||need<ranges[k]*.58)ranges[k]=Math.Pow(2,Math.Ceiling(Math.Log(need,2)));}
 }
 void OpenFile(){
 offline=exited=true;
 try{var js=new JavaScriptSerializer();foreach(string line in System.IO.File.ReadLines(input)){
 if(line.Length>6000||count>12000)throw new Exception();
 var f=js.Deserialize<Frame>(line);if(f.status==null)Receive(f);}
 Fit();status="記録  /  最後の 50 秒";
 if(test){System.IO.File.WriteAllLines("five.csv",data.Select(f=>f.t+","+string.Join(",",f.pc)));Snapshot("five-file.png");}
 }catch{status="記録の読み込みエラー";Environment.ExitCode=2;}}
 void Snapshot(string file){using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(file,System.Drawing.Imaging.ImageFormat.Png);}}
 bool lockOK; double[][] saved;
 void Tick(){
 if(test&&!offline&&count>=340&&!locked&&!stopping&&axis!=null){OnKeyDown(new KeyEventArgs(Keys.Space));saved=axis;}
 if(test&&locked&&count>=480)lockOK=Object.ReferenceEquals(saved,axis);
 if(stopping&&!exited&&exitWait.Elapsed.TotalSeconds>30){try{p.Kill();}catch{}Done();}
 if(test&&!offline&&!stopping&&!exited&&(count>=505||elapsed.Elapsed.TotalSeconds>83)){Snapshot("five-live.png");End();}
 if(exited&&(closing||test)){
 tick.Stop();if(test&&!offline){
 System.IO.File.WriteAllText("five-result.txt",status+" count="+count+" locked="+lockOK+" errors="+errors+" restored="+restored+" duration="+(data.Count>0?data.Last().t:0));
 Environment.ExitCode=restored&&lockOK&&count>=480&&axis!=null&&errors==0?0:2;}
 Close();return;}Invalidate();}
 void TextAt(Graphics g,string s,float x,float y,Color c){using(var font=new Font("Yu Gothic UI",15,GraphicsUnit.Pixel))using(var b=new SolidBrush(c))g.DrawString(s,font,b,x,y);}
 protected override void OnPaint(PaintEventArgs e){
 base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(ClientSize.Width/1060f,ClientSize.Height/746f);
 g.SmoothingMode=SmoothingMode.AntiAlias;
 Color[] colors={mint,Color.FromArgb(110,185,255),Color.FromArgb(202,163,255),warm,Color.FromArgb(249,145,175)};
 bool stale=!offline&&last.Elapsed.TotalSeconds>2;
 TextAt(g,"WaveScope Five    /    airDK    •    "+(stale&&status=="LIVE"?"受信待ち":status),24,17,white);
 TextAt(g,locked?"軸固定中":offline?"保存データ":"自動更新",480,17,locked?warm:mint);
 TextAt(g,common?"共通倍率":"個別倍率",617,17,white);
 TextAt(g,"5 成分の寄与率    "+(axis==null?"—":pct.Sum().ToString("0.0")+"%"),823,17,dim);
 double end=data.Count==0?0:data.Last().t;
 double right=end+((offline||exited)?0:Math.Min(50,last.Elapsed.TotalSeconds));
 for(int k=0;k<5;k++){
 int top=55+119*k,cy=top+56;
 using(var brush=new SolidBrush(card))g.FillRectangle(brush,22,top,1016,112);
 double limit=(common?ranges.Max():ranges[k])*zoom;
 TextAt(g,"PC"+(k+1),37,top+13,colors[k]);TextAt(g,axis==null?"—":pct[k].ToString("0.0")+"%",37,top+44,white);
 TextAt(g,"± "+limit.ToString("0.###"),37,top+74,dim);
 using(var pen=new Pen(Color.FromArgb(44,65,86))){
 for(int j=0;j<=10;j++)g.DrawLine(pen,120+j*90,top+3,120+j*90,top+109);}
 g.DrawLine(Pens.DarkSlateGray,120,cy,1020,cy);
 if(axis==null)continue;
 var state=g.Save();g.SetClip(new Rectangle(119,top+2,903,108));
 foreach(double t in marks){float x=(float)(1020-(right-t)*18);g.DrawLine(Pens.Orange,x,top,x,top+112);}
 bool clip=false;PointF? prev=null;
 using(var pen=new Pen(colors[k],1.65f))foreach(var f in data){
 double u=f.pc[k]/limit;if(Math.Abs(u)>1)clip=true;
 var pt=new PointF((float)(1020-(right-f.t)*18),(float)(cy-51*u));
 if(prev.HasValue&&pt.X-prev.Value.X<9)g.DrawLine(pen,prev.Value,pt);prev=pt;}
 g.Restore(state);if(clip)TextAt(g,"範囲外",966,top+2,warm);
 }
 for(int j=0;j<=10;j++)TextAt(g,offline?(end-50+5*j).ToString("0.0"):(j==10?"最新":(5*j-50)+"s"),103+j*90,650,dim);
 TextAt(g,"Space   軸・倍率を固定／解除      C   共通・個別倍率      M   目印      ホイール   拡大・縮小      Esc   終了",24,685,white);
 TextAt(g,"左の割合は解析時の全変動に占める比率です。波形の上下と呼吸の向きは一致するとは限りません。",24,714,dim);
 }
  [STAThread]static int Main(string[] args){Application.EnableVisualStyles();var app=new Wave(args.Contains("--test"),args.FirstOrDefault(z=>z.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase)));if(app.test){app.Opacity=0;app.ShowInTaskbar=false;}Application.Run(app);return Environment.ExitCode;}
}
