using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using Windows.Devices.Bluetooth.Advertisement;
class Signal {
 public string alias="",ad="不明",vendor="不明",note="";public int kind;
 public Dictionary<int,double>[] profile={new Dictionary<int,double>(),new Dictionary<int,double>()};
 public int id,count,n; public double mean,m2;public bool skip;public string why="学習待ち";
 public void Learn(int x){n++;double d=x-mean;mean+=d/n;m2+=d*(x-mean);} public bool used,changed;
 public List<PointF> pts=new List<PointF>();
 public float last {get{return pts.Last().X;}}
 public float db {get{return pts.Last().Y;}}
 public double Sigma(float t){
 var a=pts.Where(p=>p.X>=t-10).ToArray();if(a.Length<5)return -1;
 double m=a.Average(p=>p.Y);return Math.Sqrt(a.Average(p=>(p.Y-m)*(p.Y-m)));
 }
}
class Scope:Form{
 BluetoothLEAdvertisementWatcher watcher;
 Dictionary<ulong,Signal> map=new Dictionary<ulong,Signal>();
 Queue<float> times=new Queue<float>();
 Stopwatch sw=new Stopwatch();
 Process proc=Process.GetCurrentProcess();
 Timer timer=new Timer{Interval=250};
 Button toggle,reset,scan;bool activeScan=true;
 bool running,test;
 float t,prev;
 double cpu;
 int total,seen,valid,page,high=-128,low=128,peak,drawn;
 string state="準備中",load="";
 object gate=new object();
 Color C(string s){return ColorTranslator.FromHtml("#"+s);}
 const string light="EFF6FF",dim="ADBED0",green="52E2C2",amber="FFD07E";
 Button Btn(string name,int x,Action fn){
 var b=new Button{Text=name,BackColor=C("213D54"),ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Bounds=new Rectangle(x,24,115,38),Anchor=AnchorStyles.Top|AnchorStyles.Right,Cursor=Cursors.Hand};
 b.FlatAppearance.BorderSize=0;b.Click+=delegate{fn();};Controls.Add(b);return b;}
 public Scope(bool check){
 test=check;Text="WaveScope BLE 4   /   Bluetooth LE 電波モニター";DoubleBuffered=true;BackColor=C("0B1724");AutoScaleMode=AutoScaleMode.None;
 Font=new Font("Yu Gothic UI",15,GraphicsUnit.Pixel);ClientSize=new Size(960,790);MinimumSize=new Size(976,645);StartPosition=FormStartPosition.CenterScreen;
 toggle=Btn("停止",686,delegate{if(running)Stop();else Start();});
 scan=Btn("方式: 能動",561,delegate{activeScan=!activeScan;scan.Text=activeScan?"方式: 能動":"方式: 受動";Start();});reset=Btn("計測リセット",811,delegate{lock(gate){Clear();}Invalidate();});
 sensitivity=Btn("感度: 標準",436,delegate{level=(level+1)%3;sensitivity.Text="感度: "+new[]{"低","標準","高"}[level];});
 Setup();MouseClick+=delegate(object o,MouseEventArgs e){if(e.Button==MouseButtons.Left)Choose(e.X,e.Y);else if(e.Button==MouseButtons.Right)EditRow(e.Y);};
 MouseWheel+=delegate(object s,MouseEventArgs e){page=Math.Max(0,page-Math.Sign(e.Delta));Invalidate();};
 ResizeRedraw=true;
 Shown+=delegate{Start();timer.Start();};
 FormClosing+=delegate{timer.Stop();Stop();};
 timer.Tick+=delegate{lock(gate){
 t=(float)sw.Elapsed.TotalSeconds;

 while(times.Count>0&&times.Peek()<t-5)times.Dequeue();
 if(t-prev>=1){proc.Refresh();double c=proc.TotalProcessorTime.TotalSeconds;load=String.Format("CPU  {0:F1}%      メモリ  {1:F0} MB",100*(c-cpu)/(t-prev)/Environment.ProcessorCount,proc.WorkingSet64/1048576.0);cpu=c;prev=t;}
 }Invalidate();
 Poll();lock(gate){Evaluate();}if(test)TestSteps();if(test&&t>65&&!clicked&&usable>0)CheckUI();if(test&&(t>=105||!running))Finish();
 };
 }
 void Clear(){training=-1;done=new bool[2];truth=correct=unknown=0;after=0;shown.Clear();history.Clear();score=0;tries=restarts=resumes=usable=hits=maxUsed=events=0;lastGood=opened=nextRetry=checkedAt=0;lastEvent=-100;map.Clear();times.Clear();page=total=seen=valid=peak=drawn=0;low=128;high=-128;prev=t=0;cpu=proc.TotalProcessorTime.TotalSeconds;sw.Reset();if(running)sw.Start();}
 void Stop(){
 var w=watcher;lock(gate){running=false;sw.Stop();watcher=null;state="停止中  /  再開すると新しい計測を開始します";}
 if(w!=null){w.Received-=Receive;w.Stopped-=Ended;try{w.Stop();}catch{}}
 toggle.Text="再開";Invalidate();}
bool failed,forced;
int tries,restarts,resumes,before,usable,hits,maxUsed,events;
float lastGood,opened,nextRetry,lastEvent=-100,checkedAt;
string reason="";
void OpenRadio(){
 var old=watcher;
 lock(gate){watcher=null;failed=false;opened=t;nextRetry=0;}
 if(old!=null){try{old.Received-=Receive;old.Stopped-=Ended;old.Stop();}catch{}}
 if(!running)return;
 try{
 var w=new BluetoothLEAdvertisementWatcher();
 w.ScanningMode=activeScan?BluetoothLEScanningMode.Active:BluetoothLEScanningMode.Passive;
 w.SignalStrengthFilter.SamplingInterval=TimeSpan.Zero;
 w.Received+=Receive;w.Stopped+=Ended;
 lock(gate){watcher=w;}w.Start();
 }catch(Exception e){lock(gate){failed=true;reason="開始エラー "+e.HResult.ToString("X8");}}
}
void Start(){Stop();running=true;Clear();toggle.Text="停止";OpenRadio();}
void Ended(BluetoothLEAdvertisementWatcher w,BluetoothLEAdvertisementWatcherStoppedEventArgs a){
 lock(gate){if(w==watcher&&running){failed=true;reason="停止 "+a.Error;}}}
void Poll(){
 if(!running)return;
 var w=watcher;
 if(test&&!forced&&t>=88&&w!=null){forced=true;before=valid;w.Stop();}
 bool reopen=false;
 lock(gate){
 if(w!=null&&!failed){
 try{if(w.Status!=BluetoothLEAdvertisementWatcherStatus.Started){failed=true;reason="受信処理停止";}}
 catch{failed=true;reason="状態取得失敗";}}
 if(failed||t-Math.Max(lastGood,opened)>=30){
 if(nextRetry==0){if(!failed)reason="30秒間受信なし";nextRetry=t+Math.Min(60,2*(1<<Math.Min(5,tries)));}
 if(t>=nextRetry){tries++;restarts++;reopen=true;}
 }
 if(t-checkedAt>=0.5){Detect();checkedAt=t;}
 }
 if(reopen)OpenRadio();
}
Button sensitivity;
int level=1,score;
bool clicked,uiOK;
List<PointF> history=new List<PointF>();
List<Signal> shown=new List<Signal>();
void Choose(int x,int y){
 lock(gate){
 int dy=y*790/ClientSize.Height-222;
 if(x<30*ClientSize.Width/960||x>930*ClientSize.Width/960||dy<0||dy%51>=46||dy/51>=shown.Count)return;
 var s=shown[dy/51];s.skip=!s.skip;Detect();Invalidate();
 }}
void CheckUI(){
 lock(gate){
 int i=shown.FindIndex(a=>a.used);if(i<0)return;
 clicked=true;var s=shown[i];double m=s.mean;
 int y=(242+i*51)*ClientSize.Height/790;
 OnMouseClick(new MouseEventArgs(MouseButtons.Left,1,100,y,0));
 bool off=s.skip&&!s.used;
 OnMouseClick(new MouseEventArgs(MouseButtons.Left,1,100,y,0));
 sensitivity.PerformClick();bool high=level==2;sensitivity.PerformClick();sensitivity.PerformClick();
 uiOK=off&&!s.skip&&s.used&&s.mean==m&&high&&level==1;
 }}
static double Median(IEnumerable<double> samples){
 var x=samples.OrderBy(v=>v).ToArray();return (x[x.Length/2]+x[(x.Length-1)/2])*.5;
}
int training=-1,paired,votes,result=-1,stage,truth,correct,unknown;
float begin,after;
bool[] done=new bool[2];
string[] label={"在席","離席"};
Button[] actions=new Button[4];
string verdict="未学習";
bool classTest;
void Setup(){
 for(int i=0;i<4;i++){
 int k=i;actions[i]=Btn(new[]{"在席を学習","離席を学習","正解: 在席","正解: 離席"}[i],30+125*i,delegate{
 lock(gate){
 if(k<2)Train(k);
 else if(result<0)unknown++;
 else{truth++;if(result==k-2)correct++;}
 }});}
 Resize+=delegate{LayoutBtns();};LayoutBtns();
}
void LayoutBtns(){for(int i=0;i<4;i++)actions[i].SetBounds((30+125*i)*ClientSize.Width/960,681*ClientSize.Height/790,115*ClientSize.Width/960,36*ClientSize.Height/790);}
void Train(int mode){
 if(!running||training>=0)return;
 training=mode;begin=t+10;result=-1;done[mode]=false;
 truth=correct=unknown=0;
 foreach(var s in map.Values)s.profile[mode].Clear();
}
void Evaluate(){
 result=-1;paired=votes=0;
 if(training>=0){
 if(t<begin+30){verdict=label[training]+(t<begin?" 準備 ":" 測定 ")+Math.Ceiling((t<begin?begin:begin+30)-t)+" 秒";return;}
 done[training]=true;training=-1;after=t;
 }
 double sum=0,weight=0;
 foreach(var s in map.Values){
 var a=s.profile[0].Values;var b=s.profile[1].Values;
 s.note="";
 if(s.skip||s.kind==2){s.note="除外";continue;}
 if(a.Count<6||b.Count<6){s.note=a.Count+"/"+b.Count+" 秒";continue;}
 paired++;
 double x=Median(a),y=Median(b),gap=Math.Abs(x-y);
 double noise=1+Median(a.Select(z=>Math.Abs(z-x)))+Median(b.Select(z=>Math.Abs(z-y)));
 if(gap<Math.Max(3,1.4*noise)){s.note="差小";continue;}
 s.note="差 "+gap.ToString("F1");
 if(t-s.last>5)continue;
 var now=s.pts.Where(p=>p.X>after&&p.X>=t-10).GroupBy(p=>(int)p.X).Select(g=>g.Average(p=>(double)p.Y)).ToArray();
 if(now.Length<3)continue;
 double z0=Median(now);if(Math.Min(Math.Abs(z0-x),Math.Abs(z0-y))>Math.Max(6,noise*2))continue;
 double w=Math.Min(4,gap/noise)*(s.kind==1?1:.65);
 votes++;sum+=w*(Math.Abs(z0-y)-Math.Abs(z0-x))/gap;weight+=w;
 }
 if(!done[0]||!done[1])verdict="未学習";
 else if(votes<2)verdict="不明  /  有効信号不足";
 else if(Math.Abs(sum)<weight*.35)verdict="不明  /  判定が拮抗";
 else{result=sum>0?0:1;verdict=label[result]+" の傾向";}
}
void EditRow(int y){
 int dy=y*790/ClientSize.Height-222;
 if(dy<0||dy%51>=46||dy/51>=shown.Count)return;
 var s=shown[dy/51];
 using(var d=new Form{Text="送信元 #"+s.id+"   /   この計測中のみ",ClientSize=new Size(440,280),StartPosition=FormStartPosition.CenterParent,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
 var name=new TextBox{Bounds=new Rectangle(20,100,400,30),Text=s.alias,MaxLength=20};
 var kind=new ComboBox{Bounds=new Rectangle(20,143,400,30),DropDownStyle=ComboBoxStyle.DropDownList};
 kind.Items.AddRange(new string[]{"未分類（重みを下げて使用）","固定機器（優先）","携帯・可動機器（両判定から除外）"});kind.SelectedIndex=s.kind;
 var ok=new Button{Text="適用",Bounds=new Rectangle(300,225,120,36),DialogResult=DialogResult.OK};
 d.Controls.AddRange(new Control[]{new Label{Bounds=new Rectangle(20,12,400,84),AutoEllipsis=true,UseMnemonic=false,Text="広告名  "+s.ad+"    企業ID  "+s.vendor+"\n在席 / 離席の中央値  "+string.Join(" / ",s.profile.Select(p=>p.Count<6?"未測定":Median(p.Values).ToString("F1")+" dBm"))+"\n表示名（任意）"},name,kind,ok,new Label{Bounds=new Rectangle(20,185,410,34),Text="企業IDだけでは製品や所有者を特定できません。"}});
 d.AcceptButton=ok;
 if(d.ShowDialog(this)==DialogResult.OK){lock(gate){s.alias=name.Text.Trim();s.kind=kind.SelectedIndex;Detect();Evaluate();}}
 }}
void TestSteps(){
 if(stage==0&&actions[0].Enabled){actions[0].PerformClick();stage++;}
 if(stage==1&&done[0]&&actions[1].Enabled){actions[1].PerformClick();stage++;}
 if(stage==2&&done[1]&&shown.Count>0){var s=shown[0];s.kind=2;Detect();Evaluate();classTest=!s.used&&s.note=="除外";s.kind=0;stage++;}
}
void Detect(){
 usable=hits=score=0;double strongest=0;
 foreach(var s in map.Values){
 s.used=s.changed=false;
 if(s.kind==2){s.why="携帯除外";continue;}if(s.skip){s.why="手動除外";continue;}
 if(t<60){s.why="学習 "+s.n+" 件";continue;}
 if(s.n<6){s.why="基準不足 "+s.n+"/6";continue;}
 if(t-s.last>5){s.why="5秒超未受信";continue;}
 var a=s.pts.Where(p=>p.X>=Math.Max(60,t-8)).ToArray();
 if(a.Length<2){s.why="直近8秒不足";continue;}
 usable++;s.used=true;
 double limit=Math.Max(5-level,Math.Sqrt(s.m2/s.n)*(3-level*.6));
 // Equal weight per second, so advertising bursts cannot dominate.
 var bins=a.GroupBy(p=>(int)(t-p.X)).OrderByDescending(g=>g.Key).Select(g=>Median(g.Select(p=>(double)p.Y))).ToArray();
 if(bins.Length<2){usable--;s.used=false;s.why="時間幅不足";continue;}
 int half=bins.Length/2;
 double earlier=Median(bins.Take(half)),latest=Median(bins.Skip(bins.Length-half));
 double center=Median(bins);
 double spread=Median(bins.Select(v=>Math.Abs(v-center)));
 double ratio=Math.Min(2,Math.Max(Math.Abs(latest-earlier),1.5*spread)/limit);
 strongest=Math.Max(strongest,ratio);
 s.changed=ratio>=1;if(s.changed)hits++;
 s.why=(s.changed?"変化 ":Math.Abs(center-s.mean)>=limit?"差あり ":"対象 ")+s.mean.ToString("0.0");
 }
 maxUsed=Math.Max(maxUsed,usable);
 score=hits>=2?Math.Min(100,70+(hits-2)*10+(int)((strongest-1)*10)):(int)(30*strongest);
 if(hits>0){if(t-lastEvent>5)events++;lastEvent=t;}
 if(history.Count==0||t-history.Last().X>=.45)history.Add(new PointF(t,usable==0?-1:score));
 history.RemoveAll(p=>p.X<t-60);
}
string Health(){
 if(!running)return "停止中";
 if(nextRetry>0)return reason+"   "+Math.Ceiling(nextRetry-t)+"秒後に再試行";
 if(failed)return reason;
 if(t-Math.Max(opened,lastGood)>10)return "広告待ち  /  無受信";
 if(tries>0)return "再起動後の受信待ち";
 return valid>0?"受信中":"受信待ち";
}
 void Receive(BluetoothLEAdvertisementWatcher w,BluetoothLEAdvertisementReceivedEventArgs a){
 lock(gate){if(w!=watcher||!running)return;
 Add(a.BluetoothAddress,a.RawSignalStrengthInDBm,(float)sw.Elapsed.TotalSeconds);
 Signal src;if(map.TryGetValue(a.BluetoothAddress,out src)){
 try{var adv=a.Advertisement;if(!String.IsNullOrWhiteSpace(adv.LocalName))src.ad=adv.LocalName.Replace("\r"," ").Replace("\n"," ");
 foreach(var md in adv.ManufacturerData){src.vendor=md.CompanyId==76?"Apple候補":"0x"+md.CompanyId.ToString("X4");break;}}catch(Exception){}
 }}
 }
 void Add(ulong key,int db,float stamp){
 total++;times.Enqueue(stamp);
 if(db==127||db< -127||db>20)return;
 Signal s;if(!map.TryGetValue(key,out s)){
 if(map.Count>=256)map.Remove(map.OrderBy(k=>k.Value.last).First().Key);
 s=new Signal{id=++seen};map.Add(key,s);}
 if(tries>0)resumes++;tries=0;nextRetry=0;lastGood=stamp;valid++;low=Math.Min(low,db);high=Math.Max(high,db);s.count++;
 if(training>=0&&stamp>=begin&&stamp<begin+30)s.profile[training][(int)(stamp-begin)]=db;
 if(stamp<60)s.Learn(db);s.pts.Add(new PointF(stamp,db));s.pts.RemoveAll(p=>p.X<stamp-30);
 if(s.pts.Count>6000)s.pts.RemoveRange(0,s.pts.Count-6000);
 peak=Math.Max(peak,s.count);
 }
 void Txt(Graphics g,string text,float x,float y,float size,string color){
 using(var f=new Font("Yu Gothic UI",size,GraphicsUnit.Pixel))using(var b=new SolidBrush(C(color)))g.DrawString(text,f,b,x,y);}
 void Rect(Graphics g,int x,int y,int w,int h,string color){using(var b=new SolidBrush(C(color)))g.FillRectangle(b,x,y,w,h);}
 protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);lock(gate){Render(e.Graphics);}}
 void Render(Graphics g){
 g.ScaleTransform(ClientSize.Width/960f,ClientSize.Height/790f);
 Txt(g,"WaveScope",28,16,28,light);Txt(g,"BLE 4",186,23,20,green);
 int active=map.Values.Count(s=>t-s.last<=30);Txt(g,Health()+"    /    "+(int)t+" 秒      自動再起動 "+restarts+" 回   /   受信再開 "+resumes+" 回",30,57,15,running?green:amber);
 string[] labels={"直近 30 秒の送信元","広告受信  /  累計","受信数 / 秒   (直近 5 秒)","変化あり / 判定対象"};
 int eligible=map.Values.Count(s=>t-s.last<=3&&s.Sigma(t)>=0);
 string[] values={active.ToString(),total.ToString(),(times.Count/Math.Max(1f,Math.Min(t,5))).ToString("F1"),hits+" / "+usable};
 for(int i=0;i<4;i++){int x=30+228*i;Rect(g,x,96,216,80,"14293C");Txt(g,labels[i],x+12,104,14,dim);Txt(g,values[i],x+11,125,27,i==0?green:light);}
 var rows=map.Values.Where(s=>t-s.last<=30||s.skip).OrderBy(s=>s.id).ToList();
 page=Math.Min(page,Math.Max(0,(rows.Count-1)/6));
 Txt(g,"送信元・分類         RSSI        偏差       動き・基準     経過       在離差",33,193,15,dim);
 Txt(g,"直近 30 秒   /   −100 ～ −20 dBm",530,193,14,dim);Txt(g,(page+1)+" / "+Math.Max(1,(rows.Count+5)/6)+"   ↕",847,193,14,dim);
 int y=222;
 shown=rows.Skip(6*page).Take(6).ToList();foreach(var s in shown){
 drawn++;Rect(g,30,y,900,46,"132638");
 var sd=s.Sigma(t);string tone=s.changed?amber:s.used?green:dim;
 Txt(g,"#"+s.id.ToString("D3")+" "+new[]{"未分類","固定","携帯"}[s.kind],36,y+2,14,tone);
 string title=s.alias!=""?s.alias:s.vendor!="不明"?s.vendor:s.ad;
 if(test&&title==s.ad)title="広告名非表示";
 var saved=g.Save();g.SetClip(new Rectangle(33,y+20,120,25));Txt(g,title,36,y+21,13,dim);g.Restore(saved);
 Txt(g,s.db.ToString(),155,y+11,15,light);
 Txt(g,sd<0?"—":sd.ToString("F1") ,211,y+11,15,tone);Txt(g,s.why,269,y+11,14,tone);Txt(g,Math.Max(0,t-s.last).ToString("F1")+"秒",377,y+11,13,dim);Txt(g,s.note,447,y+11,13,dim);
 Rect(g,530,y+23,382,1,"30465A");
 using(var pen=new Pen(C(tone),1.5f))using(var brush=new SolidBrush(C(tone))){
 PointF old=new PointF();foreach(var p in s.pts){if(t-p.X>30)continue;
 var pt=new PointF(912+Math.Min(0,p.X-t)*12.7f,y+5+Math.Max(0,Math.Min(80,-20-p.Y))*.45f);
 if(old.X>0&&pt.X-old.X<26)g.DrawLine(pen,old,pt);g.FillEllipse(brush,pt.X-1.5f,pt.Y-1.5f,3,3);old=pt;}}
 y+=51;}
 if(rows.Count==0){Txt(g,running?"近くの BLE 広告を待っています":"表示できる信号がありません",309,322,21,light);
 Txt(g,"接続済みの機器は広告を送信していない場合があります。",283,367,15,dim);}
 string msg=!running?"停止中":t<60?"静止して基準を学習   残り "+Math.Ceiling(60-t)+" 秒":failed||usable==0?"判定保留  /  対象なし":hits>=2?"動きの候補  /  複数が変化":hits==1?"動きの候補  /  低信頼度":"変化は小さめ";
 Txt(g,msg,30,531,18,hits>0?amber:light);Txt(g,"スコア  "+(usable==0?"—":score.ToString())+" / 100",400,533,16,green);
 Txt(g,"候補 "+events+" 回   "+(events>0?"最終 "+(int)(t-lastEvent)+" 秒前":""),670,533,16,dim);
 Rect(g,30,563,900,70,"132638");Txt(g,"動きの指標",42,572,14,dim);Txt(g,"直近 60 秒",42,598,14,dim);
 Rect(g,150,614,766,1,"34475C");
 foreach(var p in history)if(p.Y>=0){int h=2+(int)(p.Y*.48);Rect(g,150+(int)((60+p.X-t)*12.65),616-h,6,h,p.Y>=70?amber:green);}
 for(int k=0;k<4;k++)actions[k].Enabled=running&&training<0&&(k<2||done[0]&&done[1]);
 Txt(g,!running?"停止中":verdict,30,640,20,result>=0?green:amber);
 Txt(g,"在席 "+(done[0]?"済":"未")+"    離席 "+(done[1]?"済":"未")+"     両方学習 "+paired+"    有効 "+votes,300,644,15,light);
 Txt(g,"正解 "+correct+" / "+truth+"    不明 "+unknown,702,644,14,dim);
 Txt(g,"準備 10 秒 ＋ 学習 30 秒。正解ボタンは評価のみ。",535,689,14,dim);
 Txt(g,"右クリックで機器情報・名前・分類   /   左クリックで除外   /   ホイールでページ移動",30,727,14,light);
 Txt(g,"再開・方式変更・リセットで学習と分類を消去。自動保存なし",30,756,14,dim);Txt(g,load,673,756,14,dim);
 }
 void Finish(){
 timer.Stop();lock(gate){
 using(var bmp=new Bitmap(Width,Height)){DrawToBitmap(bmp,new Rectangle(0,0,Width,Height));bmp.Save("v4.png",System.Drawing.Imaging.ImageFormat.Png);}
 System.IO.File.WriteAllText("v4-test.txt",String.Format("{0} {1} seconds={2:F1} reports={3} valid={4} sources={5} maxPerSource={6} range={7}..{8} drawn={9} {10}",Health(),watcher==null?"none":watcher.Status.ToString(),t,total,valid,seen,peak,low,high,drawn,load)+" before="+before+" restart="+restarts+" resumes="+resumes+" maxUsed="+maxUsed+" paired="+paired+" class="+classTest+" vendor="+map.Values.Count(a=>a.vendor!="不明")+" names="+map.Values.Count(a=>a.ad!="不明")+" events="+events+" ui="+uiOK+" learned="+map.Values.Count(a=>a.n>=6));
 Environment.ExitCode=classTest&&paired>=2&&uiOK&&before>0&&resumes>0&&drawn>0&&maxUsed>=2?0:2;
 }Close();}
 [STAThread] static void Main(string[] args){Application.EnableVisualStyles();bool check=args.Contains("--test");
 using(var f=new Scope(check)){
 if(args.Contains("--unit")){
 f.done[0]=f.done[1]=true;
 for(int j=1;j<=2;j++){for(int i=0;i<10;i++){f.Add((ulong)j,-60,i);var a=f.map[(ulong)j];a.profile[0][i]=-60;a.profile[1][i]=-72;}}
 f.t=10;f.Evaluate();if(f.result!=0)Environment.ExitCode=11;
 for(int j=1;j<=2;j++)for(int i=11;i<=21;i++)f.Add((ulong)j,-72,i);
 f.t=21;f.Evaluate();if(f.result!=1)Environment.ExitCode=12;
 f.map[1].kind=2;f.Evaluate();if(f.result!=-1)Environment.ExitCode=13;
 f.Clear();
 for(int i=0;i<60;i++)for(int j=1;j<=3;j++)f.Add((ulong)j,-60,i);
 for(int i=60;i<=68;i++)for(int j=1;j<=3;j++)f.Add((ulong)j,-60,i);
 f.t=68;f.Detect();if(f.usable!=3||f.hits!=0)Environment.ExitCode=3;
 for(int j=1;j<=2;j++){for(int k=0;k<5;k++)f.Add((ulong)j,-70,69+k);f.t=73;f.Detect();if(f.hits!=j||f.map[1].mean!=-60||(f.score>=70)!=(j==2))Environment.ExitCode=4;}
 for(int k=74;k<=84;k++)for(int j=1;j<=2;j++)f.Add((ulong)j,-70+k%2,k);
 f.t=84;f.Detect();if(f.usable!=2||f.hits!=0||f.score>=30||!f.map[1].why.StartsWith("差あり"))Environment.ExitCode=8;
 for(int k=85;k<=89;k++)for(int j=1;j<=2;j++)f.Add((ulong)j,-60,k);
 f.t=89;f.Detect();if(f.hits!=2)Environment.ExitCode=9;
 for(int k=90;k<=99;k++)for(int j=1;j<=2;j++)f.Add((ulong)j,-60,k);
 f.t=99;f.Detect();if(f.score!=0||f.hits!=0)Environment.ExitCode=10;
 f.t=109;f.Detect();if(f.usable!=0)Environment.ExitCode=5;
 f.running=true;f.sw.Start();f.t=130;f.Poll();if(f.nextRetry!=132)Environment.ExitCode=6;
 f.Stop();f.t=120;f.Poll();if(f.restarts!=0)Environment.ExitCode=7;return;}
 if(check){f.Opacity=0;f.ShowInTaskbar=false;}
 Application.Run(f);}}
}
