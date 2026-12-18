using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace QingDan
{
    public partial class Desk
    {
        StackPanel Dialog(string title)
        {
            var panel = new StackPanel { Margin=new Thickness(15,12,15,14) };
            var h=Label(title,18,Ink);
            h.FontWeight=FontWeights.Bold;
            h.Margin=new Thickness(0,0,0,9);
            panel.Children.Add(h);
            modal=new Window { Title=title, Owner=Main, Icon=Main.Icon, Width=350, SizeToContent=SizeToContent.Height,
                MaxHeight=SystemParameters.WorkArea.Height-15, WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false, FontFamily=Main.FontFamily, Language=Main.Language,
                FontSize=13, Foreground=Ink, Background=Paint("#F8F8F5"), Resources=Main.Resources,
                Content=new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto } };
            modal.Loaded += (s,e) => { var w=(Window)s; w.Height=w.ActualHeight; Fit(w); };
            modal.PreviewKeyDown += (s,e) => { if (e.Key==Key.Escape) { e.Handled=true; modal.Close(); } };
            modal.Closed += (s,e) => modal=null;
            return panel;
        }
        Button ActionButton(Panel p, string caption, Action action, bool primary=false)
        {
            var b=new Button { Content=caption, Margin=new Thickness(0,3,5,3), Padding=new Thickness(10,6,10,6),
                Background=primary ? Paint("#DD522A") : Paint("#ECEDE8"),
                Foreground=primary ? Brushes.White : Ink };
            b.Click += (s,e) => Try(action);
            p.Children.Add(b);
            return b;
        }
        static StackPanel Line(Panel panel)
        {
            var row=new StackPanel {Orientation=Orientation.Horizontal};
            panel.Children.Add(row);
            return row;
        }
        static void Heading(Panel p, string label)
        {
            var h=Label(label,13,Muted);
            h.Margin=new Thickness(0,6,0,4);
            p.Children.Add(h);
        }
        StackPanel Footer(Panel panel, Action save, string caption)
        {
            var row=Line(panel);
            row.Margin=new Thickness(0,10,0,0);
            row.HorizontalAlignment=HorizontalAlignment.Right;
            ActionButton(row,"取消",()=>modal.Close());
            ActionButton(row,caption, save,true);
            return row;
        }
        Func<string> DuePicker(StackPanel p, string initial)
        {
            var d=new Item {Due=initial};
            DateTime? value=d.Deadline();
            var line=Line(p);
            var picker=new DatePicker {SelectedDate=value, Width=134, FontSize=13, VerticalAlignment=VerticalAlignment.Center};
            var timed=new CheckBox {Content="指定时间", IsChecked=value.HasValue && initial.Length>10,
                VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(11,0,8,0), FontSize=12};
            var clockBox=new TextBox { Text=value.HasValue && initial.Length>10 ? value.Value.ToString("HH:mm",CultureInfo.InvariantCulture) : "09:00",
                Width=62, MaxLength=5, Padding=new Thickness(7,6,7,6), ToolTip="24 小时制，例如 14:30", IsEnabled=timed.IsChecked==true };
            line.Children.Add(picker); line.Children.Add(timed); line.Children.Add(clockBox);
            bool changed=false;
            picker.SelectedDateChanged += (s,e) => { changed=true; if (!picker.SelectedDate.HasValue) timed.IsChecked=false; };
            timed.Checked += (s,e) => { changed=true; if (!picker.SelectedDate.HasValue) picker.SelectedDate=DateTime.Today;
                clockBox.IsEnabled=true; clockBox.Focus(); clockBox.SelectAll(); };
            timed.Unchecked += (s,e) => { changed=true; clockBox.IsEnabled=false; };
            clockBox.TextChanged += (s,e) => changed=true;
            var row=Line(p);
            ActionButton(row,"今天",()=>picker.SelectedDate=DateTime.Today);
            ActionButton(row,"明天",()=>picker.SelectedDate=DateTime.Today.AddDays(1));
            ActionButton(row,"清除",()=>{ changed=true; picker.SelectedDate=null; timed.IsChecked=false; });
            var hint=Label(!value.HasValue && !String.IsNullOrEmpty(initial) ? "原截止时间无法识别，请重新选择或清除。" : "不指定时间时，当天结束后才算逾期。",12,Muted);
            hint.Margin=new Thickness(0,4,0,4);
            p.Children.Add(hint);
            return () =>
            {
                if (!changed) return initial;
                if (!picker.SelectedDate.HasValue) return null;
                string day=Item.DateKey(picker.SelectedDate.Value);
                if (timed.IsChecked!=true) return day;
                DateTime at;
                if (!DateTime.TryParseExact(clockBox.Text.Trim().Replace('：',':'),"H:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out at))
                {
                    clockBox.Focus(); clockBox.SelectAll();
                    throw new FormatException("请填写有效的 24 小时时间，例如 09:30。");
                }
                return day+"T"+at.ToString("HH:mm", CultureInfo.InvariantCulture);
            };
        }
        void DeadlineDialog()
        {
            var p=Dialog("截止时间");
            var getDue=DuePicker(p,draft);
            Footer(p,()=>
            {
                draft=getDue();
                Text("DueText",draft==null ? "" : " "+DateTime.Parse(draft,CultureInfo.InvariantCulture).ToString(draft.Length==10?"M/d":"M/d HH:mm"));
                modal.Close(); Get<TextBox>("Entry").Focus();
            },"确定");
            modal.ShowDialog();
        }
        void Edit(Item item)
        {
            var p=Dialog("事项详情");
            var entry=new TextBox { Text=item.Title, FontSize=14, TextWrapping=TextWrapping.Wrap, MaxHeight=78, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            p.Children.Add(entry);
            Heading(p,"截止时间");
            var getDue=DuePicker(p,item.Due);
            Heading(p,"备注");
            var notes=new TextBox { Text=item.Notes, Height=86, AcceptsReturn=true, TextWrapping=TextWrapping.Wrap,
                VerticalContentAlignment=VerticalAlignment.Top, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            p.Children.Add(notes);
            Heading(p,"创建于  "+(item.Created ?? "未记录")+(item.Done ? "\n完成于  "+(item.Finished ?? item.Day ?? "未记录") : ""));
            Action save=()=>
            {
                if (String.IsNullOrWhiteSpace(entry.Text)) { entry.Focus(); throw new ArgumentException("请输入事项名称。"); }
                string due=getDue();
                Store.Change(d=>
                {
                    var task=d.Items.Single(i=>i.Id==item.Id);
                    task.Title=entry.Text.Trim(); task.Due=due; task.Notes=notes.Text;
                });
                modal.Close(); Refresh(false);
            };
            var actions=Footer(p,save,"保存");
            var del=ActionButton(actions,"删除",()=>
            {
                if (!Confirm("确定删除这条事项？")) return;
                Delete(item); modal.Close();
            });
            actions.Children.Remove(del); actions.Children.Insert(0,del);
            del.Foreground=Accent; del.Background=Pale; del.Margin=new Thickness(0,3,48,3);
            entry.KeyDown += (s,e)=>{ if (e.Key==Key.Enter) { e.Handled=true; Try(save); } };
            modal.ShowDialog();
        }
        bool Confirm(string prompt)
        {
            return MessageBox.Show(modal ?? Main, prompt, Main.Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        void Export(IEnumerable<Item> list)
        {
            if (!list.Any()) { MessageBox.Show(modal ?? Main,"没有可导出的事项。",Main.Title); return; }
            var chooser=new SaveFileDialog { Filter="CSV 表格|*.csv", FileName="Tasklet-"+Item.DateKey(DateTime.Today)+".csv", DefaultExt=".csv" };
            if (chooser.ShowDialog(modal ?? Main)!=true) return;
            Storage.Export(chooser.FileName,list);
            MessageBox.Show(modal ?? Main,"已导出 "+list.Count()+" 条事项。",Main.Title);
        }
        const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName="QingDanDesk";
        static bool StartsWithWindows()
        {
            using (var key=Registry.CurrentUser.OpenSubKey(RunKey))
                return key!=null && key.GetValue(RunName)!=null;
        }
        void Options()
        {
            var p=Dialog("设置");
            var start=new CheckBox {Content="登录 Windows 时打开 Tasklet", Margin=new Thickness(0,5,0,10)};
            try { start.IsChecked=StartsWithWindows(); } catch { start.IsEnabled=false; }
            start.Click += (s,e) =>
            {
                try
                {
                    using (var key=Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (start.IsChecked==true) key.SetValue(RunName,"\""+Assembly.GetExecutingAssembly().Location+"\"");
                        else key.DeleteValue(RunName,false);
                    }
                }
                catch (Exception ex) { start.IsChecked=start.IsChecked!=true; Program.Error(ex); }
            };
            p.Children.Add(start);
            var pin=new CheckBox {Content="窗口置顶", IsChecked=prefs.Pinned};
            pin.Click += (s,e)=>Pin();
            p.Children.Add(pin);
            Heading(p,"本地数据文件");
            var path=Label(Store.FileName,13,Ink);
            path.Margin=new Thickness(0,2,0,8);
            p.Children.Add(path);
            var row=Line(p);
            ActionButton(row,"打开文件夹",()=>Process.Start("explorer.exe","\""+Path.GetDirectoryName(Store.FileName)+"\""));
            if (!Store.Locked)
            {
                ActionButton(row,"更改位置",()=>
                {
                    using (var dialog=new Forms.FolderBrowserDialog {Description="选择新的存储目录，原文件将保留"})
                    {
                        if (dialog.ShowDialog(new OwnerHandle(modal))!=Forms.DialogResult.OK) return;
                        Store.Relocate(dialog.SelectedPath);
                        path.Text=Store.FileName;
                    }
                });
                Heading(p,"导出与恢复");
                var tools=Line(p);
                ActionButton(tools,"导出全部 CSV",()=>Export(Store.Data.Items));
                ActionButton(tools,"从备份恢复",()=>Recovery(false));
                if (!Store.Data.Imported) ActionButton(Line(p),"导入旧版数据库",()=>Recovery(true));
                p.Children.Add(Label("历史页面可按日期导出。上一次保存的内容会保留为 items.json.bak。",12,Muted));
            }
            else
            {
                p.Children.Add(Label(Store.Problem,13,Accent));
                ActionButton(p,"选择数据文件或旧版数据库",()=>Recovery(false), true);
                ActionButton(p,"新建独立空清单",()=>
                {
                    if (!Confirm("原文件会保留，之后将使用新的空清单。继续吗？")) return;
                    Store.Recover(null); modal.Close(); ClearMessage(); Refresh(true);
                });
            }
            Heading(p,"Tasklet   2.2.2   ·   仅在本机保存");
            var lastRow=Line(p);
            lastRow.HorizontalAlignment=HorizontalAlignment.Right;
            ActionButton(lastRow,"退出程序",()=>{ modal.Close(); Exit(); });
            ActionButton(lastRow,"完成",()=>modal.Close(),true);
            modal.ShowDialog();
        }
        class OwnerHandle : Forms.IWin32Window
        {
            public IntPtr Handle {get;private set;}
            public OwnerHandle(Window owner) { Handle=new System.Windows.Interop.WindowInteropHelper(owner).Handle; }
        }
        void Recovery(bool import)
        {
            var picker=new OpenFileDialog {Filter=import ? "旧版清单|*.sqlite3" : Store.Locked ?
                "Tasklet 数据或旧版清单|*.json;*.bak;*.sqlite3" : "Tasklet 数据|*.json;*.bak", InitialDirectory=Path.GetDirectoryName(Store.FileName)};
            if (picker.ShowDialog(modal)!=true) return;
            if (import) Store.Import(picker.FileName);
            else
            {
                if (!Confirm("将切换到所选文件的副本，当前文件会保留。继续吗？")) return;
                Store.Recover(picker.FileName);
            }
            modal.Close(); ClearMessage(); History(false);
            Message("已加载 "+Store.Data.Items.Count+" 条事项");
        }
    }
}
