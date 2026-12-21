using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

class Radio {
 const string dll="wlanapi.dll";
 [DllImport(dll)] static extern uint WlanOpenHandle(uint v,IntPtr r,out uint n,out IntPtr h);
 [DllImport(dll)] static extern uint WlanCloseHandle(IntPtr h,IntPtr r);
 [DllImport(dll)] static extern uint WlanEnumInterfaces(IntPtr h,IntPtr r,out IntPtr list);
 [DllImport(dll)] static extern uint WlanQueryInterface(IntPtr h,ref Guid id,uint op,IntPtr r,out uint size,out IntPtr data,IntPtr type);
 [DllImport(dll)] static extern void WlanFreeMemory(IntPtr p);
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Info {
 public Guid id; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string name; public int state;
 }
 IntPtr h; Info nic; double next;
 public void Close(){if(h!=IntPtr.Zero) WlanCloseHandle(h,IntPtr.Zero);h=IntPtr.Zero;next=0;}
 static void Check(uint e){if(e!=0) throw new Exception(e==5?"アクセス拒否 (5)   Windows の位置情報の許可を確認してください":e==1062?"WLAN AutoConfig サービスが停止中です":"無線 API エラー "+e);}
 public int Read(double t,out string name){
 uint n;
 if(h==IntPtr.Zero)Check(WlanOpenHandle(2,IntPtr.Zero,out n,out h));
 if(t>=next){
 IntPtr list;Check(WlanEnumInterfaces(h,IntPtr.Zero,out list));
 try{
 int best=0;
 for(int i=0;i<Marshal.ReadInt32(list);i++){
 Info a=(Info)Marshal.PtrToStructure(IntPtr.Add(list,8+i*Marshal.SizeOf(typeof(Info))),typeof(Info));
 if(a.state!=1)continue;
 int rank=a.name.IndexOf("AX211",StringComparison.OrdinalIgnoreCase)>=0?2:1;
 if(rank>best){nic=a;best=rank;}
 }
 if(best==0)throw new Exception("接続中の Wi-Fi がありません。接続後に自動で再開します");
 next=t+2;
 }finally{WlanFreeMemory(list);}
 }
 name=nic.name;
 IntPtr p;Check(WlanQueryInterface(h,ref nic.id,0x10000102,IntPtr.Zero,out n,out p,IntPtr.Zero));
 try{if(n<4)throw new Exception("RSSI のデータ長が不足しています");
 int v=Marshal.ReadInt32(p);if(v>=0||v< -127)throw new Exception("有効な RSSI を取得できません");return v;}
 finally{WlanFreeMemory(p);}
 }
}
class StreamData {
 public List<PointF> points=new List<PointF>();
 public float avg,sd,rate,changes;
 public void Add(float t,int v){
 points.Add(new PointF(t,v));points.RemoveAll(p=>p.X<t-30);
 var a=points.Where(p=>p.X>=t-5).ToArray();
 avg=a.Average(p=>p.Y);sd=(float)Math.Sqrt(a.Average(p=>(p.Y-avg)*(p.Y-avg)));
 float d=t-a[0].X;int count=0;
 for(int i=1;i<a.Length;i++)if(a[i].Y!=a[i-1].Y)count++;
 rate=d>0?(a.Length-1)/d:0;changes=d>0?count/d:0;
 }
}
class MonitorWindow:Form {
 StreamData data=new StreamData();
 Stopwatch clock=Stopwatch.StartNew();
 Radio radio=new Radio();
 string status="接続を確認中",usage="計測中";
 bool demo,paused,busy,closing;
 int epoch;
 float now,baseline=-1,start=-1;
 double last,prevCpu;
 Process proc=Process.GetCurrentProcess();
 Button pause,mode,cal;
 System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 Color col(string c){return ColorTranslator.FromHtml("#"+c);}
 Button Make(string s,int x,int w,Action act){
 Button b=new Button{Text=s,FlatStyle=FlatStyle.Flat,BackColor=col("20374A"),ForeColor=Color.White,Tag=new Rectangle(x,26,w,38),Cursor=Cursors.Hand};
 b.FlatAppearance.BorderSize=0;b.Click+=delegate{act();};Controls.Add(b);return b;
 }
 void ResetData(){data=new StreamData();start=baseline=-1;}
 void Switch(){timer.Interval=100;epoch++;ResetData();status=paused?"一時停止中":"準備中";mode.Text=demo?"実測に戻る":"デモ表示";pause.Text=paused?"再開":"一時停止";Invalidate();}
 public MonitorWindow(){
 Text="WaveScope  |  Wi-Fi 電波モニター";DoubleBuffered=true;BackColor=col("0B1724");AutoScaleMode=AutoScaleMode.None;
 ClientSize=new Size(960,620);MinimumSize=new Size(780,550);StartPosition=FormStartPosition.CenterScreen;
 mode=Make("",540,115,delegate{demo=!demo;paused=false;Switch();});
 pause=Make("",665,110,delegate{paused=!paused;Switch();});
 cal=Make("静止基準を測る",785,145,delegate{start=now;baseline=-1;});
 Resize+=delegate{Arrange();};Arrange();Switch();
 timer.Interval=100;timer.Tick+=delegate{Tick();};timer.Start();
 }
 void Arrange(){float w=ClientSize.Width/960f,h=ClientSize.Height/620f;
 foreach(Button b in Controls){Rectangle r=(Rectangle)b.Tag;b.SetBounds((int)(r.X*w),(int)(r.Y*h),(int)(r.Width*w),(int)(r.Height*h));}
 Font=new Font("Yu Gothic UI",14*Math.Min(w,h),GraphicsUnit.Pixel);Invalidate();}
 protected override void OnFormClosing(FormClosingEventArgs e){closing=true;timer.Stop();if(!busy)radio.Close();base.OnFormClosing(e);}
 void Tick(){
 double t=clock.Elapsed.TotalSeconds;
 if(t-last>=1){proc.Refresh();double cpu=proc.TotalProcessorTime.TotalSeconds;
 usage=string.Format("CPU  {0:0.0}%     メモリ  {1:0} MB",100*(cpu-prevCpu)/(t-last)/Environment.ProcessorCount,proc.WorkingSet64/1048576.0);prevCpu=cpu;last=t;}
 if(paused||busy){Invalidate();return;}
 if(demo){Sim((float)t);Invalidate();return;}
 busy=true;int ver=epoch;
 ThreadPool.QueueUserWorkItem(delegate(object unused){
 string label="";int value=0;
 try{value=radio.Read(t,out label);}catch(Exception e){radio.Close();label=e.Message;}
 float stamp=(float)clock.Elapsed.TotalSeconds;
 try{BeginInvoke((Action)delegate{
 busy=false;if(ver!=epoch)return;
 if(status!=label||stamp-now>1.5f)ResetData();
 status=label;
 if(value!=0)Sample(stamp,value);
 timer.Interval=value==0?1500:100;Invalidate();
 });}catch(InvalidOperationException){if(closing)radio.Close();}
 });
 }
 void Sim(float t){status="デモ専用の合成信号  /  実測値ではありません";Sample(t,(int)Math.Round(-55+Math.Sin(t*2)+(t%18>12?6*Math.Sin(t*9):0)));}
 void Sample(float t,int v){now=t;data.Add(t,v);
 if(start>=0&&now-start>=10){var a=data.points.Where(p=>p.X>=start).ToArray();double m=a.Average(p=>p.Y);baseline=(float)Math.Sqrt(a.Average(p=>Math.Pow(p.Y-m,2)));start=-1;}}
 const string white="E7F2FC",gray="A2B7CA",mint="45E0C2",gold="FFC66A";
 void Write(Graphics g,string s,float x,float y,float size,string c){
 using(var f=new Font("Yu Gothic UI",size,GraphicsUnit.Pixel))using(var b=new SolidBrush(col(c)))g.DrawString(s,f,b,x,y);}
 void Box(Graphics g,int x,int y,int w,int h){using(var b=new SolidBrush(col("132638")))g.FillRectangle(b,x,y,w,h);}
 protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);Draw(e.Graphics);}
 void Draw(Graphics g){
 g.ScaleTransform(ClientSize.Width/960f,ClientSize.Height/620f);g.SmoothingMode=SmoothingMode.AntiAlias;
 bool ok=data.points.Count>0;cal.Enabled=ok&&start<0;
 Write(g,"WaveScope",28,15,29,white);Write(g,"Wi-Fi   /   RSSI モニター",30,52,14,gray);
 Write(g,(demo?"DEMO    ":ok?"LIVE    ":"")+status,30,86,16,demo||!ok?gold:mint);
 string[] labels={"受信強度   dBm","平均   dBm","標準偏差   dB","読取回数 / 秒","値の変化 / 秒"};
 float[] nums={ok?data.points.Last().Y:0,data.avg,data.sd,data.rate,data.changes};
 for(int i=0;i<5;i++){int x=30+182*i;Box(g,x,126,172,86);Write(g,labels[i],x+12,136,15,gray);Write(g,ok?nums[i].ToString(i==0?"0":"0.0"):"—",x+10,158,30,i==0?mint:white);}
 Box(g,30,228,900,234);Write(g,"受信強度の推移    /    30 秒間",47,239,16,white);
 Write(g,"平均・標準偏差・回数は直近 5 秒",657,241,14,gray);
 float top=ok?Math.Min(0,(float)Math.Ceiling(data.points.Max(p=>p.Y)/5)*5+5):-40;
 float span=ok?Math.Max(20,(float)Math.Ceiling((top-data.points.Min(p=>p.Y)+2)/4)*4):40;
 using(var pen=new Pen(col("294055"))){
 for(int i=0;i<=4;i++){int y=282+i*35;g.DrawLine(pen,95,y,905,y);Write(g,(top-span*i/4).ToString("0"),46,y-10,14,gray);}
 for(int i=0;i<=6;i++)Write(g,i==6?"現在":(i*5-30)+"s",80+135*i,430,13,gray);}
 if(data.points.Count>1)using(var pen=new Pen(col(mint),2))g.DrawLines(pen,data.points.Select(p=>new PointF(905+(p.X-now)*27,282+(top-p.Y)*140/span)).ToArray());
 string msg=start>=0?"基準を測定中   あと "+Math.Ceiling(10-now+start)+" 秒間、周囲を静かにしてください":baseline<0?"周囲が静かな状態で「静止基準を測る」を押すと、10 秒間の変動と比較できます。":
 "静止時の標準偏差  "+baseline.ToString("0.0")+" dB      "+(data.sd>Math.Max(1,baseline*2)?"変動が大きくなっています":"大きな変動はありません");
 Write(g,msg,30,481,17,baseline>=0?mint:white);
 Write(g,"RSSI の変動には干渉や通信状況も影響します。人の有無は判定できません。CSI は取得していません。",30,519,15,gray);
 Write(g,"値の変化は前回と異なる読取値の回数です。機器内部の更新頻度は不明です。",30,545,14,gray);
 Write(g,"アプリの負荷     "+usage,30,582,14,gray);
 Write(g,"ローカル計測  /  自動保存なし",720,582,14,gray);
 }
 [STAThread] static int Main(string[] args){
 Application.EnableVisualStyles();
 using(var f=new MonitorWindow()){
 if(args.Length==1&&args[0]=="--test"){
 f.timer.Stop();f.Opacity=0;f.ShowInTaskbar=false;f.Show();f.mode.PerformClick();if(!f.demo)return 5;
 for(int i=0;i<=310;i++){f.Sim(i/10f);if(i==10)f.start=1;}
 if(f.data.points.Count!=301||Math.Abs(f.data.rate-10)>.01||f.baseline<0||f.data.sd<=1)return 2;
 using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(0,0,f.Width,f.Height));bmp.Save("preview.png",System.Drawing.Imaging.ImageFormat.Png);}
 f.pause.PerformClick();if(!f.paused||f.data.points.Count!=0)return 3;
 f.mode.PerformClick();f.Tick();for(int i=0;i<100 && f.busy;i++){Thread.Sleep(20);Application.DoEvents();}if(f.busy)return 6;System.IO.File.WriteAllText("state.txt",f.status);f.Close();var d=new StreamData();d.Add(0,-50);d.Add(1,-54);if(d.avg!=-52||d.sd!=2||d.changes!=1)return 4;
 return 0;}
 Application.Run(f);return 0;}
 }
}
