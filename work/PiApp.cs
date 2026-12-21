using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Linq;
class App:Form{
 public class Frame {public double seconds;public double?[][] rows;public string error;}
 List<Frame> frames=new List<Frame>();
 Process ssh;bool test;string status="SSH 接続中";int count,offset;
 Timer clock=new Timer{Interval=250}; Stopwatch wait=Stopwatch.StartNew();
 void Post(Action a){try{BeginInvoke(a);}catch(InvalidOperationException){}}
 void Start(){
 frames.Clear();offset=count=0;status="SSH 接続中";wait.Restart();
 var p=new Process();p.StartInfo=new ProcessStartInfo("ssh.exe","-T -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=6 -o ServerAliveInterval=5 -o ServerAliveCountMax=2 toaru@wavepi.local python3 wavescope/monitor.py --json"){
 CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
 ssh=p;
 p.OutputDataReceived+=(o,e)=>{if(e.Data==null)return;try{var f=new JavaScriptSerializer().Deserialize<Frame>(e.Data);
 Post(delegate{if(p!=ssh)return;wait.Restart();count++;frames.Add(f);frames.RemoveAll(x=>x.seconds<f.seconds-60);
 status=f.error!=""?"測定待ち  "+f.error:f.rows.All(r=>!r[2].HasValue)?"airDK 受信待ち":"LIVE   /   "+count+" 回";});}catch{Post(delegate{status="形式エラー";});}};
 p.ErrorDataReceived+=(o,e)=>{if(e.Data!=null)Post(delegate{if(p==ssh)status=e.Data;});};
 try{p.Start();p.BeginOutputReadLine();p.BeginErrorReadLine();}catch(Exception ex){status=ex.Message;ssh=null;}
 }
 void End(){var p=ssh;ssh=null;if(p!=null){try{if(!p.HasExited)p.Kill();}catch{}p.Dispose();}}
 App(bool testing){
 test=testing;Text="WaveScope Pi   /   airDK";ClientSize=new Size(940,640);MinimumSize=new Size(840,600);DoubleBuffered=true;BackColor=Color.FromArgb(11,23,36);ResizeRedraw=true;
 var b=new Button{Text="再接続",Bounds=new Rectangle(805,26,105,36),Anchor=AnchorStyles.Top|AnchorStyles.Right,BackColor=Color.FromArgb(35,61,84),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
 b.Click+=delegate{End();Start();};Controls.Add(b);
 MouseWheel+=delegate(object o,MouseEventArgs e){offset=Math.Max(0,offset-Math.Sign(e.Delta)*4);};
 FormClosing+=delegate{clock.Stop();End();};
 var elapsed=new Stopwatch();
 Shown+=delegate{Start();elapsed.Start();clock.Start();};
 clock.Tick+=delegate{Invalidate();if(test&&(elapsed.Elapsed.TotalSeconds>32||count>=14)){
 using(var bmp=new Bitmap(Width,Height)){DrawToBitmap(bmp,new Rectangle(0,0,Width,Height));bmp.Save("pi-preview.png",System.Drawing.Imaging.ImageFormat.Png);}
 var n=frames.SelectMany(f=>f.rows).Count(r=>r[2].HasValue);
 System.IO.File.WriteAllText("pi-live.txt",status+" frames="+count+" values="+n);
 Environment.ExitCode=n>0&&count>=10?0:2;Close();}};
 }
 static Color mint=Color.FromArgb(78,224,199),dim=Color.LightSteelBlue;
 void T(Graphics g,string text,int x,int y,int size,Color c){using(var f=new Font("Yu Gothic UI",size,GraphicsUnit.Pixel))using(var b=new SolidBrush(c))g.DrawString(text,f,b,x,y);}
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;g.ScaleTransform(ClientSize.Width/940f,ClientSize.Height/640f);
 T(g,"WaveScope Pi",25,16,28,Color.White);T(g,"airDK    /    Wi-Fi RSSI",235,25,18,mint);
 bool stale=wait.Elapsed.TotalSeconds>5;
 T(g,(stale?"更新停止   ":"")+status,27,59,14,stale?Color.Orange:dim);
 T(g,"送信元                 受信強度           変動幅の指標          直近 60 秒    /    −95 ～ −20 dBm",29,101,16,dim);
 if(frames.Count==0)return;
 var last=frames.Last();offset=Math.Min(offset,Math.Max(0,(last.rows.Length-1)/4*4));int y=136;
 foreach(var r in last.rows.Skip(offset).Take(4)){
 using(var b=new SolidBrush(Color.FromArgb(19,39,57)))g.FillRectangle(b,26,y,887,100);
 Color c=r[1]<3000?mint:Color.FromArgb(132,184,255);
 T(g,"#"+r[0].Value.ToString("00"),40,y+13,20,c);T(g,r[1]+" MHz",40,y+52,14,dim);
 T(g,stale?"—":r[2].HasValue?r[2]+" dBm":"欠測",163,y+31,21,Color.White);
 T(g,stale||!r[3].HasValue?"—":r[3].Value.ToString("F1")+" dB",302,y+32,19,r[3]>=4?Color.Orange:dim);
 for(int i=0;i<4;i++)g.DrawLine(Pens.DarkSlateGray,434,y+13+i*24,896,y+13+i*24);
 using(var p=new Pen(c,2)){PointF? prev=null;foreach(var f in frames){
 var a=f.rows.FirstOrDefault(z=>z[0]==r[0]);if(a==null||!a[2].HasValue){prev=null;continue;}
 var pt=new PointF(896-(float)(last.seconds-f.seconds)*7.7f,y+13+Math.Max(0,Math.Min(72,(-(float)a[2].Value-20)*.96f)));
 if(prev.HasValue&&pt.X-prev.Value.X<13)g.DrawLine(p,prev.Value,pt);else g.DrawEllipse(p,pt.X-1,pt.Y-1,2,2);prev=pt;}}
 y+=111;}
 T(g,"直近 8 回の変動が 4 dB 以上で橙色。空白は欠測。送信元番号は接続ごとに変わります。",28,585,15,dim);
 T(g,"有線 SSH   /   受動測定   /   ホイールでページ移動   /   CSI・在席判定なし",28,611,14,mint);
 }
 [STAThread]static void Main(string[] args){Application.EnableVisualStyles();var f=new App(args.Contains("--test"));if(f.test){f.Opacity=0;f.ShowInTaskbar=false;}Application.Run(f);}
}
