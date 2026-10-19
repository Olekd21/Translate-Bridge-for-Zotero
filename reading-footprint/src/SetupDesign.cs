using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
namespace ReadingFootprintSetup {
 public sealed partial class SetupWindow {
  readonly Color blue=Color.FromArgb(40,116,232),ink=Color.FromArgb(32,48,74),muted=Color.FromArgb(122,135,155),line=Color.FromArgb(232,238,247),surface=Color.FromArgb(246,249,254);
  readonly TextBox destination=new TextBox();
  readonly Label summary=new Label(),browserStatus=new Label(),heading=new Label(),description=new Label(),footerNote=new Label(),finishBrowser=new Label();
  readonly Button install=new Button(),back=new Button(),skip=new Button();
  readonly Panel[] pages={new Panel(),new Panel(),new Panel()};
  readonly Panel[] sideItems={new Panel(),new Panel(),new Panel()};
  Panel sidebar;float scale;int step;bool browserConnected;
  readonly string[] stepNames={"安装到本机","连接浏览器","开始阅读"},stepNotes={"为阅读留一个位置","只需首次确认","每一页，都算数"};
  int S(float v){return (int)Math.Round(v*scale);}
  Font Face(float px,bool bold=false){return new Font("Microsoft YaHei UI",px*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
  void Place(Control c,int x,int y,int w,int h){c.SetBounds(S(x),S(y),S(w),S(h));}
  public SetupWindow():this(0){}
  public SetupWindow(float previewScale){
   using(var g=CreateGraphics())scale=previewScale>0?previewScale:g.DpiX/96f;
   if(previewScale<=0){var a=Screen.PrimaryScreen.WorkingArea;scale=Math.Min(scale,Math.Min((a.Width-70f)/920,(a.Height-85f)/650));}
   scale=Math.Max(.85f,scale);AutoScaleMode=AutoScaleMode.None;Font=Face(14);BackColor=Color.White;
   Text="安装阅读足迹";ClientSize=new Size(S(920),S(650));FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;Icon=CreateBrandIcon();
   sidebar=new Panel{BackColor=surface};Place(sidebar,0,0,224,650);Controls.Add(sidebar);BuildSidebar();
   Place(heading,264,60,616,45);heading.Font=Face(27,true);heading.ForeColor=ink;Controls.Add(heading);
   Place(description,264,119,616,48);description.Font=Face(14);description.ForeColor=muted;Controls.Add(description);
   foreach(var p in pages){Place(p,264,186,616,322);p.BackColor=Color.White;Controls.Add(p);}
   BuildLocation();BuildBrowser();BuildFinish();
   Place(summary,264,525,616,42);summary.Font=Face(12);summary.ForeColor=blue;Controls.Add(summary);
   var separator=new Panel{BackColor=line};Place(separator,224,578,696,1);Controls.Add(separator);
   Place(footerNote,264,594,200,30);footerNote.Font=Face(12);footerNote.ForeColor=muted;footerNote.TextAlign=ContentAlignment.MiddleLeft;Controls.Add(footerNote);
   ConfigureButton(back,"上一步",488,594,96,38,false,delegate{ShowStep(step-1);});Controls.Add(back);
   ConfigureButton(skip,"稍后连接",598,594,112,38,false,delegate{ShowStep(2);});skip.FlatAppearance.BorderSize=0;Controls.Add(skip);
   ConfigureButton(install,"安装并继续",730,594,150,38,true,Next);Controls.Add(install);AcceptButton=install;
   poll.Interval=2000;poll.Tick+=delegate{RefreshConnection();};poll.Start();FormClosed+=delegate{poll.Stop();poll.Dispose();};ShowStep(0);
  }
  void AddLabel(Control p,string text,int x,int y,int w,int h,float size,Color color,bool bold=false){var l=new Label{Text=text,Font=Face(size,bold),ForeColor=color};Place(l,x,y,w,h);p.Controls.Add(l);}
  void BuildSidebar(){
   Image brand;using(var s=typeof(SetupWindow).Assembly.GetManifestResourceStream("brand.png"))using(var image=Image.FromStream(s))brand=(Image)image.Clone();
   var logo=new PictureBox{Image=brand,SizeMode=PictureBoxSizeMode.StretchImage};Place(logo,28,40,46,46);sidebar.Controls.Add(logo);
   AddLabel(sidebar,"阅读足迹",28,102,175,36,23,ink,true);AddLabel(sidebar,"READING FOOTPRINT",29,144,177,25,10,muted);
   for(int i=0;i<3;i++){var p=sideItems[i];Place(p,16,224+i*74,192,64);sidebar.Controls.Add(p);AddLabel(p,(i+1).ToString("00"),13,15,34,30,14,blue);AddLabel(p,stepNames[i],49,10,137,28,14,ink,true);AddLabel(p,stepNotes[i],49,37,138,23,11,muted);}
   AddLabel(sidebar,"只在本机保存 · 无需账号",28,576,178,25,11,muted);AddLabel(sidebar,"版本 "+Version,28,605,178,24,11,muted);
  }
  void ConfigureButton(Button b,string text,int x,int y,int w,int h,bool primary,Action action){b.Text=text;Place(b,x,y,w,h);b.Font=Face(13,primary);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=line;b.BackColor=primary?blue:Color.White;b.ForeColor=primary?Color.White:ink;b.Cursor=Cursors.Hand;b.UseVisualStyleBackColor=false;b.Click+=delegate{try{action();}catch(Exception e){SetNotice(e.Message,true);}};}
  void ButtonAt(Control p,string t,int x,int y,int w,Action a,bool primary=false){var b=new Button();ConfigureButton(b,t,x,y,w,38,primary,a);p.Controls.Add(b);}
  void BuildLocation(){
   AddLabel(pages[0],"保存位置",0,0,600,28,15,ink,true);
   destination.Text=@"E:\CodexProjects\Reading-Footprint\App";if(File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"安装信息.txt")))destination.Text=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
   destination.Font=Face(13);destination.BorderStyle=BorderStyle.FixedSingle;Place(destination,0,45,466,31);pages[0].Controls.Add(destination);
   ButtonAt(pages[0],"更改位置",482,41,134,delegate{using(var d=new FolderBrowserDialog()){d.Description="选择非 C 盘的安装目录";if(d.ShowDialog(this)==DialogResult.OK)destination.Text=Path.Combine(d.SelectedPath,"ReadingFootprint");}});
   AddLabel(pages[0],"程序与记录保存在同一个目录，更新时保留已有记录。",0,94,616,44,13,muted);
   var sep=new Panel{BackColor=line};Place(sep,0,155,616,1);pages[0].Controls.Add(sep);
   AddLabel(pages[0],"轻轻一点，看见今天的阅读",0,188,600,30,17,ink,true);
   AddLabel(pages[0],"桌面小图标与右下角托盘，随时展开今日阅读。\n网页扩展识别正在阅读的内容，自动记录与分类。",0,234,610, h:64,size:14,color:muted);
  }
  void Status(Label l,Control p){Place(l,464,0,152,28);l.Font=Face(13);l.TextAlign=ContentAlignment.MiddleRight;l.ForeColor=muted;l.Text="等待连接";p.Controls.Add(l);}
  void BuildBrowser(){
   AddLabel(pages[1],"让浏览器认识阅读足迹",0,0,400,30,16,ink,true);Status(browserStatus,pages[1]);
   AddLabel(pages[1],"01   添加网页扩展",0,50,600,28,15,ink,true);
   AddLabel(pages[1],"打开扩展管理页，开启“开发者模式”，选择\n“加载已解压的扩展程序”。文件夹路径会自动复制。",0,85,610,49,13,muted);
   ButtonAt(pages[1],"Google Chrome",0,144,180,delegate{OpenBrowser("chrome");});ButtonAt(pages[1],"Microsoft Edge",192,144,180,delegate{OpenBrowser("msedge");});
   AddLabel(pages[1],"02   确认连接",0,213,600,28,15,ink,true);
   AddLabel(pages[1],"扩展安装后，点下方按钮，在浏览器里确认一次即可。",0,246,610,27,13,muted);
   ButtonAt(pages[1],"连接浏览器",0,281,180,PairBrowser,true);
  }
  void BuildFinish(){
   AddLabel(pages[2],"已经为你准备好",0,0,610,35,20,ink,true);
   AddLabel(pages[2],"本地程序",0,69,300,28,14,ink);AddLabel(pages[2],"已安装",466,69,150,28,14,blue);
   AddLabel(pages[2],"网页扩展",0,113,300,28,14,ink);Place(finishBrowser,466,113,150,28);finishBrowser.Font=Face(14);pages[2].Controls.Add(finishBrowser);
   var sep=new Panel{BackColor=line};Place(sep,0,171,616,1);pages[2].Controls.Add(sep);
   AddLabel(pages[2],"把时间留给阅读",0,211,610,32,18,ink,true);
   AddLabel(pages[2],"点击桌面蓝色图标，展开今天的阅读时长。\n收起图标、关闭记录窗口后，托盘仍继续记录。",0,258,610, h:64,size:14,color:muted);
  }
  void Next(){if(step==0){if(installed)ShowStep(1);else Install();}else if(step==1)ShowStep(2);else{OpenApp();Close();}}
  void SetNotice(string text,bool error){summary.ForeColor=error?Color.FromArgb(175,68,86):blue;summary.Text=text;}
  void ShowStep(int next){step=Math.Max(0,Math.Min(2,next));summary.Text="";for(int i=0;i<3;i++){pages[i].Visible=i==step;sideItems[i].BackColor=i==step?Color.FromArgb(229,239,255):surface;}heading.Text=new[]{"让阅读时间，有迹可循","连接你的浏览器","从下一页开始"}[step];description.Text=new[]{"一个安静的阅读伴侣，陪你积累每一天。","首次加载扩展需要你确认，之后无需重复设置。","读过的内容、花过的时间，都会留在这里。"}[step];UpdateNavigation();}
  void UpdateNavigation(){footerNote.Text="步骤 "+(step+1)+" / 3";back.Visible=step>0;skip.Visible=step==1;bool ready=step!=1||browserConnected;install.Enabled=ready;install.Text=step==0?(installed?"继续设置":"安装并继续"):step==2?"开始使用":ready?"下一步":"等待连接";install.BackColor=ready?blue:surface;install.ForeColor=ready?Color.White:muted;finishBrowser.Text=browserConnected?"已连接":"稍后连接";finishBrowser.ForeColor=browserConnected?blue:muted;}
  static Icon CreateBrandIcon(){using(var s=typeof(SetupWindow).Assembly.GetManifestResourceStream("brand.ico"))using(var icon=new Icon(s,48,48))return(Icon)icon.Clone();}
 }
}
