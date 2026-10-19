using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace ReadingFootprint {
    // 无激活浮窗：展开、收起和拖动均不夺走浏览器的前台焦点。
    public sealed class ReadingWidget : Form {
        readonly Color blue=Color.FromArgb(40,116,232),ink=Color.FromArgb(28,42,65),muted=Color.FromArgb(115,129,150);
        readonly Image logo;readonly Action open,togglePause,hide;
        readonly Button collapse=new Button(),pause=new Button(),details=new Button();
        readonly Label heading=new Label(),today=new Label(),count=new Label(),title=new Label(),state=new Label(),current=new Label();
        float scale;bool expanded,dragging,paused;Point anchor,start;double total,seconds;int items;string readingState="等待阅读",readingTitle="";
        public event Action<int,int> PositionChanged;
        int S(int n){return (int)Math.Round(n*scale);}
        Font F(float px,bool bold=false){return new Font("Microsoft YaHei UI",px*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override void WndProc(ref Message m){if(m.Msg==0x21){m.Result=new IntPtr(3);return;}base.WndProc(ref m);}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x00000080;return p;}}
        public ReadingWidget(Icon icon,Action open,Action togglePause,Action hide){
            using(var g=CreateGraphics())scale=g.DpiX/96f;
            this.open=open;this.togglePause=togglePause;this.hide=hide;using(var stream=typeof(ReadingWidget).Assembly.GetManifestResourceStream("brand.png"))using(var image=Image.FromStream(stream))logo=(Image)image.Clone();Icon=icon;
            Text="阅读足迹 · 桌面图标";AccessibleName=Text;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;BackColor=Color.White;DoubleBuffered=true;StartPosition=FormStartPosition.Manual;
            Add(heading,"今日阅读",24,20,220,25,14,true);Add(today,"0 分钟",24,65,280,53,34,false);today.ForeColor=ink;Add(count,"今天的第一段阅读，从这里开始",24,122,276,22,12,false);
            Add(state,"等待阅读",24,173,275,23,12,false);Add(title,"打开网页，留下今天的阅读足迹",24,205,272,47,16,true);Add(current,"",24,259,270,22,12,false);
            Button(collapse,"收起",258,13,50,32,delegate{SetExpanded(false);},false);
            Button(pause,"暂停计时",24,306,128,38,togglePause,true);Button(details,"全部记录",164,306,132,38,open,false);
            var menu=new ContextMenuStrip();menu.Items.Add("全部阅读记录",null,delegate{open();});menu.Items.Add("隐藏桌面图标",null,delegate{hide();});ContextMenuStrip=menu;
            MouseDown+=delegate(object sender,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;dragging=false;anchor=Cursor.Position;start=Location;Capture=true;};
            MouseMove+=delegate(object sender,MouseEventArgs e){if(!Capture)return;var delta=new Size(Cursor.Position.X-anchor.X,Cursor.Position.Y-anchor.Y);if(Math.Abs(delta.Width)+Math.Abs(delta.Height)>4)dragging=true;if(dragging)Location=start+delta;};
            MouseUp+=delegate(object sender,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;Capture=false;if(dragging){Clamp();if(PositionChanged!=null)PositionChanged(Left,Top);}else if(!expanded)SetExpanded(true);};
            SetExpanded(false);
        }
        void Add(Label label,string text,int x,int y,int w,int h,int size,bool bold){label.Text=text;label.SetBounds(S(x),S(y),S(w),S(h));label.Font=F(size,bold);label.ForeColor=bold?ink:muted;label.AutoEllipsis=true;Controls.Add(label);}
        void Button(Button button,string text,int x,int y,int w,int h,Action action,bool primary){button.Text=text;button.SetBounds(S(x),S(y),S(w),S(h));button.Font=F(12,primary);button.BackColor=primary?blue:Color.FromArgb(240,245,252);button.ForeColor=primary?Color.White:blue;button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;button.Cursor=Cursors.Hand;button.Click+=delegate{action();};Controls.Add(button);}
        public void SetPosition(int x,int y){var area=Screen.PrimaryScreen.WorkingArea;Location=x<0||y<0?new Point(area.Right-S(76),area.Bottom-S(150)):new Point(x,y);Clamp();}
        void Clamp(){var area=Screen.FromPoint(Location).WorkingArea;Location=new Point(Math.Max(area.Left,Math.Min(Left,area.Right-Width)),Math.Max(area.Top,Math.Min(Top,area.Bottom-Height)));}
        public void TogglePanel(){SetExpanded(!expanded);}
        void SetExpanded(bool value){expanded=value;ClientSize=new Size(S(expanded?320:52),S(expanded?368:52));foreach(Control c in Controls)c.Visible=expanded;Text=expanded?"阅读足迹 · 今日阅读":"阅读足迹 · 桌面图标";AccessibleName=Text;
            using(var p=new GraphicsPath()){float r=S(expanded?18:13);p.AddArc(0,0,r*2,r*2,180,90);p.AddArc(Width-r*2,0,r*2,r*2,270,90);p.AddArc(Width-r*2,Height-r*2,r*2,r*2,0,90);p.AddArc(0,Height-r*2,r*2,r*2,90,90);p.CloseFigure();var old=Region;Region=new Region(p);if(old!=null)old.Dispose();}Clamp();UpdateLabels();Invalidate();}
        public void UpdateReading(string status,string name,double todaySeconds,double currentSeconds,int readItems,bool isPaused){readingState=status;readingTitle=name;total=todaySeconds;seconds=currentSeconds;items=readItems;paused=isPaused;UpdateLabels();Invalidate();}
        void UpdateLabels(){today.Text=total>=3600?((int)total/3600)+" 小时 "+((int)total%3600/60)+" 分":((int)total/60)+" 分钟";count.Text=items>0?"今天读过 "+items+" 项内容":"今天的第一段阅读，从这里开始";state.Text=readingState;state.ForeColor=readingState=="正在阅读"?blue:muted;title.Text=String.IsNullOrEmpty(readingTitle)?paused?"稍作休息，随时继续":"打开网页，留下今天的阅读足迹":readingTitle;current.Text=readingState=="正在阅读"?"本次 "+TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss"):"只记录前台阅读，后台自动暂停";pause.Text=paused?"继续计时":"暂停计时";}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;if(!expanded){e.Graphics.DrawImage(logo,new Rectangle(S(4),S(4),S(44),S(44)));if(readingState=="正在阅读"){using(var brush=new SolidBrush(Color.White))e.Graphics.FillEllipse(brush,S(37),S(37),S(11),S(11));using(var brush=new SolidBrush(blue))e.Graphics.FillEllipse(brush,S(40),S(40),S(5),S(5));}}else{using(var pen=new Pen(Color.FromArgb(229,236,246),S(1)))e.Graphics.DrawLine(pen,S(24),S(159),S(296),S(159));}}
        protected override void Dispose(bool disposing){if(disposing)logo.Dispose();base.Dispose(disposing);}
    }
}
