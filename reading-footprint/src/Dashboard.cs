using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ReadingFootprint {
    // 使用系统已有WebView2展示本机界面；不打开浏览器、不使用用户浏览器资料。
    public sealed class Dashboard : Form {
        readonly string token, directory;
        readonly WebView2 view;
        readonly Label loading;
        bool quitting, initialized, notesRequested, wereadRequested, ready;
        public Dashboard(string token, string directory, Icon icon) {
            this.token = token; this.directory = directory;
            Text = "阅读足迹"; Icon = icon;
            Size = new Size(1100,820); MinimumSize = new Size(640,480);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(247,249,253);
            loading = new Label { Dock=DockStyle.Fill, Text="正在打开阅读足迹…", TextAlign=ContentAlignment.MiddleCenter, Font=new Font("Microsoft YaHei UI",12) };
            view = new WebView2 { Dock=DockStyle.Fill, DefaultBackgroundColor=BackColor };
            Controls.Add(view); Controls.Add(loading);
            Shown += async delegate {
                if (initialized) return; initialized = true;
                try {
                    var environment = await CoreWebView2Environment.CreateAsync(null,Path.Combine(directory,"window-cache"));
                    await view.EnsureCoreWebView2Async(environment);
                    view.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                    view.CoreWebView2.Settings.AreDevToolsEnabled = false;
                    view.CoreWebView2.Settings.IsStatusBarEnabled = false;
                    view.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
                    view.CoreWebView2.WebMessageReceived += delegate(object sender,CoreWebView2WebMessageReceivedEventArgs e) {
                        try {
                        string message=e.TryGetWebMessageAsString();
                        if(message.StartsWith("open:")){Uri target;if(Uri.TryCreate(message.Substring(5),UriKind.Absolute,out target)&&target.Scheme=="http"&&target.Host=="127.0.0.1"&&target.Port==Runtime.Port&&target.AbsolutePath=="/connect")System.Diagnostics.Process.Start(target.AbsoluteUri);}
                        if(message.StartsWith("source:")){Uri link;if(Uri.TryCreate(message.Substring(7),UriKind.Absolute,out link)&&(link.Scheme=="https"||link.Scheme=="http"))System.Diagnostics.Process.Start(link.AbsoluteUri);}
                        if(message=="exports")System.Diagnostics.Process.Start(Path.Combine(directory,"exports"));
                        if(message=="extensions"){var chrome=@"C:\Program Files\Google\Chrome\Application\chrome.exe";if(File.Exists(chrome))System.Diagnostics.Process.Start(chrome,"chrome://extensions/");else System.Diagnostics.Process.Start("msedge.exe","edge://extensions/");}
                        if(message=="folder")System.Diagnostics.Process.Start(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"browser-extension"));
                        } catch(Exception error){MessageBox.Show(this,"未能打开浏览器："+error.Message,"阅读足迹",MessageBoxButtons.OK,MessageBoxIcon.Information);}
                    };
                    view.CoreWebView2.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
                    view.CoreWebView2.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs e) {
                        Uri target;
                        if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out target) || target.Scheme!="http" || target.Host!="127.0.0.1" || target.Port!=Runtime.Port) e.Cancel=true;
                    };
                    view.CoreWebView2.NavigationCompleted += delegate { loading.Hide();ready=true;if(notesRequested)ShowNotes();if(wereadRequested)ShowWeread(); };
                    view.CoreWebView2.Navigate(Runtime.Origin+"/#" + token);
                } catch(Exception error) {
                    loading.Text = "本地窗口启动失败\n\n" + error.Message + "\n\n请检查 Microsoft Edge WebView2 Runtime 是否可用。\n阅读记录仍保存在本机，没有自动切换到浏览器。";
                }
            };
            Resize += delegate { if(WindowState==FormWindowState.Minimized) Hide(); };
        }
        public async void ShowNotes(){notesRequested=true;if(ready){await view.CoreWebView2.ExecuteScriptAsync("window.showNotes && window.showNotes()");notesRequested=false;}}
        public async void ShowWeread(){wereadRequested=true;if(ready){await view.CoreWebView2.ExecuteScriptAsync("window.showWeread && window.showWeread()");wereadRequested=false;}}
        public void ShowDashboard() { Show(); WindowState=FormWindowState.Normal; Activate(); }
        public void Quit() { quitting=true; Close(); }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if(!quitting && e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; Hide(); }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing) { if(disposing) view.Dispose(); base.Dispose(disposing); }
    }
}
