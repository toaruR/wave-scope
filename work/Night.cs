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
 public bool active{get;set;} public string session{get;set;} public string state{get;set;} public int frames{get;set;} public int remaining{get;set;} public int retries{get;set;} public int gaps{get;set;} public string at{get;set;} public double t{get;set;} public int seq{get;set;} public int rssi{get;set;} public int fc{get;set;} public double[] db{get;set;} public string status{get;set;}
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
 Button begin,finish,fetch;
 Frame info;bool pending;
 Button Add(string label,int x,Action fn){
 var b=new Button{Text=label,BackColor=card,ForeColor=white,FlatStyle=FlatStyle.Flat,Width=144,Height=34,Left=x,Top=687,Anchor=AnchorStyles.Bottom|AnchorStyles.Left,TabStop=false,Enabled=false};
 b.FlatAppearance.BorderSize=0;b.Click+=delegate{fn();};Controls.Add(b);return b;}
 const string host="toaru@wavepi.local", opts="-4 -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=8 -o ServerAliveInterval=5 -o ServerAliveCountMax=2 ";
 static ProcessStartInfo Cmd(string cmd){return new ProcessStartInfo("ssh.exe",opts+"-T "+host+" sudo -n /usr/bin/python3 -I /opt/wavescope-csi/night.py "+cmd){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};}
 static void Transfer(string session,string path){
 if(!System.Text.RegularExpressions.Regex.IsMatch(session,@"^[0-9]{8}-[0-9]{6}-[a-f0-9]{6}$"))throw new Exception();
 string tmp=path+"."+Guid.NewGuid().ToString("N")+".part";
 using(var q=Process.Start(new ProcessStartInfo("scp.exe",opts+host+":/var/lib/wavescope-night/"+session+"/frames.jsonl \""+tmp+"\""){UseShellExecute=false,CreateNoWindow=true})){
 q.WaitForExit();if(q.ExitCode!=0||new System.IO.FileInfo(tmp).Length==0)throw new Exception("転送失敗");}
 using(var f=System.IO.File.OpenRead(tmp)){f.Seek(-1,System.IO.SeekOrigin.End);if(f.ReadByte()!=10)throw new Exception("末尾が不完全です");}
 System.IO.File.Move(tmp,path);}
 void Command(string cmd){
 string path=null,id=info.session;
 if(cmd=="stop"&&MessageBox.Show("今回の記録を終了しますか？","WaveScope",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
 if(cmd=="get")using(var d=new SaveFileDialog{FileName="airDK-"+id+".jsonl",Filter="CSI 記録|*.jsonl",OverwritePrompt=false}){
 if(d.ShowDialog()!=DialogResult.OK)return;path=d.FileName;if(System.IO.File.Exists(path)){MessageBox.Show("別のファイル名を選んでください");return;}}
 pending=true;
 System.Threading.Tasks.Task.Run(delegate{
 try{if(path!=null){Transfer(id,path);Post(delegate{MessageBox.Show("保存しました\n"+path);});}
 else using(var q=Process.Start(Cmd(cmd))){q.StandardInput.Close();q.WaitForExit();if(q.ExitCode!=0)throw new Exception(q.StandardError.ReadToEnd());}}
 catch(Exception e){Post(delegate{MessageBox.Show("操作失敗。接続・空き容量・記録状態を確認してください。\n"+e.Message);});}
 finally{Post(delegate{pending=false;});}
 });}
 void UpdateInfo(Frame f){
 if(info!=null&&info.session!=f.session&&f.active&&f.frames==0){data.Clear();axis=null;locked=false;marks.Clear();count=0;}
 info=f;
 status=f.active?(f.state=="recording"?"記録中":f.state=="retry"?"受信再試行待ち":f.state=="closing"?"終了処理中":"準備・受信待ち"):
 f.state=="idle"?"待機中":f.state=="busy"?"他の測定と競合":f.state=="disk"?"容量不足":f.state=="finished"||f.state=="stopped"?"記録終了":"中断・要確認";
 if(f.active&&f.state=="recording")status+="  残り "+TimeSpan.FromSeconds(f.remaining).ToString(@"hh\:mm\:ss");
 }
 Wave(bool check,string file){
 test=check;input=file;Text="WaveScope Night   /   CSI 主成分     •     Space で軸・倍率固定     M で目印     ホイールで倍率     閉じても Pi で記録継続";
 DoubleBuffered=true;ResizeRedraw=true;BackColor=bg;AutoScaleMode=AutoScaleMode.None;
 ClientSize=new Size(1060,746);MinimumSize=new Size(1000,695);StartPosition=FormStartPosition.CenterScreen;
 go=new Button();
 if(file==null){
 begin=Add("12 時間記録",22,delegate{Command("start");});
 finish=Add("記録停止",174,delegate{Command("stop");});
 fetch=Add("最新を回収",326,delegate{Command("get");});}KeyPreview=true;
 KeyDown+=delegate(object o,KeyEventArgs e){
 if(e.KeyCode==Keys.Escape)Close();
 if(e.KeyCode==Keys.M&&data.Count>0)marks.Add(data.Last().t);
 if(e.KeyCode==Keys.C)common=!common;
 if(e.KeyCode==Keys.Space)e.SuppressKeyPress=true;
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
 proc.StartInfo=Cmd("watch");
 var js=new JavaScriptSerializer();
 proc.OutputDataReceived+=(o,e)=>{if(e.Data==null){Post(delegate{if(p==proc)Done();});return;}
 try{var f=js.Deserialize<Frame>(e.Data);Post(delegate{if(proc==p)Receive(f);});}
 catch{Post(delegate{errors++;});}};
 proc.ErrorDataReceived+=(o,e)=>{if(e.Data!=null&&test)System.IO.File.AppendAllText("five-run.log",e.Data+Environment.NewLine);};
 try{proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();}catch{status="SSH 起動エラー";Done();}
 }
 void End(){
 if(stopping||exited)return;
 stopping=true;exitWait.Restart();status="表示を終了中";go.Enabled=false;
 try{p.StandardInput.Close();}catch{}
 }
 void Done(){
 exited=true;go.Text="再接続";go.Enabled=true;
 status="SSH 切断・再接続待ち";exitWait.Restart();
 }
 void Receive(Frame f){
 if(f.status!=null){UpdateInfo(f);return;}
 if(data.Count>0&&(f.t<data.Last().t||f.t-data.Last().t>50)){data.Clear();axis=null;locked=false;marks.Clear();} if(f.db==null||f.db.Length!=52||f.fc!=128||f.db.Any(x=>x<0||x>100||double.IsNaN(x))){errors++;return;}
 if(stopping)return;
 last.Restart();count++;seqs.Add(f.seq);
 double mean=f.db.Average();f.shape=f.db.Select(v=>v-mean).ToArray();
 data.Add(f);data.RemoveAll(z=>z.t<f.t-50);
 if(offline)return;
 if(locked&&axis!=null)Project(f);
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
 TrackBar seek;
 void OpenFile(){
 offline=exited=true;
 seek=new TrackBar{Minimum=0,Maximum=10000,Value=10000,Width=960,Top=685,Left=24,TickStyle=TickStyle.None,Anchor=AnchorStyles.Left|AnchorStyles.Bottom};
 Controls.Add(seek);seek.ValueChanged+=delegate{ReadWindow();};ReadWindow();}
 void ReadWindow(){
 data.Clear();count=0;axis=null;marks.Clear();
 try{var js=new JavaScriptSerializer();
 using(var stream=System.IO.File.OpenRead(input)){
 long offset=(long)(stream.Length*(seek.Value/10000.0));
 stream.Position=Math.Max(0,offset-310000);
 using(var r=new System.IO.StreamReader(stream)){
 if(stream.Position>0)r.ReadLine();
 long n=stream.Position;
 string line;while((line=r.ReadLine())!=null){
 if(line.Length>6000)throw new Exception();
 var f=js.Deserialize<Frame>(line);if(f.status==null)Receive(f);
 n+=line.Length+1;if(n>=offset&&f.t>=50)break;}}
 }
 Fit();status="再生  "+(count>0?data.Last().at:"データなし");
 }catch{status="読み込み失敗";Environment.ExitCode=2;}}
 void Snapshot(string file){using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(file,System.Drawing.Imaging.ImageFormat.Png);}}

 void Tick(){
 if(!offline){
 begin.Enabled=!pending&&!exited&&info!=null&&!info.active;
 finish.Enabled=!pending&&!exited&&info!=null&&info.active;
 fetch.Enabled=begin.Enabled&&info.frames>0;
 if(exited&&!closing&&!test&&exitWait.Elapsed.TotalSeconds>5){info=null;locked=false;Start();}
 if(stopping&&!exited&&exitWait.Elapsed.TotalSeconds>4){try{p.Kill();}catch{}Done();}
 }
 if(test&&offline&&Environment.GetEnvironmentVariable("NIGHT_SEEK_TEST")=="1")seek.Value=5000;
 if(test&&(offline||count>=80||elapsed.Elapsed.TotalSeconds>36||exited)){
 test=false;bool ok=axis!=null&&errors==0&&count>=12;
 System.IO.File.WriteAllText("night-result.txt",status+" count="+count+" errors="+errors+" PCA="+(axis!=null));
 Environment.ExitCode=ok?0:2;Close();return;}
 if(exited&&closing){tick.Stop();Close();return;}Invalidate();}
 void TextAt(Graphics g,string s,float x,float y,Color c){using(var font=new Font("Yu Gothic UI",15,GraphicsUnit.Pixel))using(var b=new SolidBrush(c))g.DrawString(s,font,b,x,y);}
 protected override void OnPaint(PaintEventArgs e){
 base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(ClientSize.Width/1060f,ClientSize.Height/746f);
 g.SmoothingMode=SmoothingMode.AntiAlias;
 Color[] colors={mint,Color.FromArgb(110,185,255),Color.FromArgb(202,163,255),warm,Color.FromArgb(249,145,175)};
 bool stale=!offline&&last.Elapsed.TotalSeconds>2;
 TextAt(g,"WaveScope Night    /    airDK    •    "+(stale&&status=="LIVE"?"受信待ち":status),24,17,white);
 TextAt(g,locked?"軸固定中":offline?"保存データ":"自動更新",480,17,locked?warm:mint);
 TextAt(g,common?"共通倍率":"個別倍率",617,17,white);
 TextAt(g,"5 成分の寄与率    "+(axis==null?"—":pct.Sum().ToString("0.0")+"%"),823,17,dim);
 double end=data.Count==0?0:data.Last().t;
 double right=end+((offline||exited||info==null||!info.active)?0:Math.Min(50,last.Elapsed.TotalSeconds));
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
 if(!offline&&info!=null)TextAt(g,(info.session??"")+"    "+info.frames.ToString("N0")+" 件   欠測 >1秒 "+info.gaps+" 回   再試行 "+info.retries+" 回",485,690,mint);
 TextAt(g,offline?"スライダーで移動   /   横軸は開始からの秒数   /   表示は再計算した直近約 50 秒":"閉じても Pi で継続   /   終了後に最新の記録を回収できます。次の開始前に回収してください。診断用ではありません。",24,723,dim);
 }
  [STAThread]static int Main(string[] args){if(args.Length==2&&args[0]=="--copy-test"){try{Transfer(args[1],System.IO.Path.GetFullPath("trial.jsonl"));return 0;}catch{return 3;}}Application.EnableVisualStyles();var app=new Wave(args.Contains("--test"),args.FirstOrDefault(z=>z.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase)));if(app.test){app.Opacity=0;app.ShowInTaskbar=false;}Application.Run(app);return Environment.ExitCode;}
}
