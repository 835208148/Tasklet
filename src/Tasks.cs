using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QingDan
{
    public partial class Desk
    {
        int tab, scope, page;
        const int PageSize=50;
        bool history;
        string draft, dragging;
        List<Item> visible = new List<Item>();
        List<Item> results = new List<Item>();
        readonly string[] tabs = {"All","Open","Done"}, ranges = {"AnyDate","Day","Seven","Range"};
        DateTime expires;
        Action undo;

        void BindTasks()
        {
            var entry = Get<TextBox>("Entry");
            entry.TextChanged += (s,e) => Show("Hint", entry.Text.Length == 0);
            entry.KeyDown += (s,e) => { if (e.Key == Key.Enter) { e.Handled = true; AddItem(); } };
            entry.GotKeyboardFocus += (s,e) => Get<Border>("Composer").BorderBrush=Paint("#EA8967");
            entry.LostKeyboardFocus += (s,e) => Get<Border>("Composer").BorderBrush=Paint("#DCDDDA");
            Click("Add", AddItem);
            Click("Calendar", DeadlineDialog);
            Click("History", () => History(true));
            Click("Back", () => History(false));
            Click("Undo", () => { if (undo != null) Try(undo); });
            Click("Prev", () => { page--; Refresh(true); });
            Click("Next", () => { page++; Refresh(true); });
            Click("ExportRange", () => Export(results));
            for (int i=0; i<tabs.Length; i++)
            {
                int n = i;
                Click(tabs[i], () => { tab=n; Refresh(true); });
            }
            foreach (string name in new[] {"Start","End"})
            {
                var picker = Get<DatePicker>(name);
                picker.SelectedDate = DateTime.Today;
                picker.SelectedDateChanged += (s,e) => { page=0; Refresh(true); };
            }
            for (int i=0; i<ranges.Length; i++)
            {
                int n = i;
                Click(ranges[i], () => { scope=n; page=0; Refresh(true); });
            }
            Get<TextBox>("Search").TextChanged += (s,e) => { page=0; Refresh(true); };
        }
        void OnKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && history) { History(false); e.Handled=true; }
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key == Key.N) { History(false); Get<TextBox>("Entry").Focus(); e.Handled=true; }
            if (e.Key == Key.F) { History(true); Get<TextBox>("Search").SelectAll(); e.Handled=true; }
            if (e.Key == Key.Z && undo != null && !(Keyboard.FocusedElement is TextBox))
            { Try(undo); e.Handled=true; }
        }
        void History(bool on)
        {
            history=on;
            page=0;
            Show("Normal", !on); Show("Archive", on);
            Refresh(true);
            if (on) Get<TextBox>("Search").Focus();
        }
        void Message(string value, Action restore=null)
        {
            undo = restore;
            expires = DateTime.Now.AddSeconds(restore == null ? 5 : 8);
            Text("Status", value);
            Show("Undo", undo != null);
        }
        void ClearMessage()
        {
            undo=null; expires=DateTime.MinValue; Show("Undo",false);
            Info();
        }
        void Info()
        {
            if (expires != DateTime.MinValue) return;
            Text("Status", Store.Locked ? "数据读取失败 · 请打开设置" :
                history ? "共 " + results.Count + " 条记录" :
                tab == 2 ? "仅显示今天完成的事项" : "已保存在本机");
        }
        void AddItem()
        {
            var input = Get<TextBox>("Entry");
            string value = input.Text.Trim();
            if (value.Length == 0) { input.Focus(); return; }
            Try(() =>
            {
                var item = new Item {Title=value, Created=Item.Stamp(DateTime.Now), Due=draft};
                Store.Change(d => d.Items.Insert(0,item));
                if (tab == 2) tab=1;
                input.Clear(); draft=null; Text("DueText","");
                Refresh(true); input.Focus();
            });
        }
        void Toggle(Item t)
        {
            Store.Change(d => d.Items.Single(i=>i.Id==t.Id).Toggle(DateTime.Now));
            Refresh(false);
            Message(t.Done ? "已移回未完成" : "已完成一项", () =>
            {
                Store.Change(d =>
                {
                    var item=d.Items.Single(i=>i.Id==t.Id);
                    item.Done=t.Done; item.Finished=t.Finished; item.Day=t.Day;
                });
                ClearMessage(); Refresh(false);
            });
        }
        void Delete(Item t)
        {
            int index=Store.Data.Items.FindIndex(i=>i.Id==t.Id);
            var next=Store.Data.Items.Skip(index+1).FirstOrDefault();
            Store.Change(d => d.Items.RemoveAt(index));
            Refresh(false);
            Message("已删除事项", () =>
            {
                Store.Change(d =>
                {
                    int at = next == null ? -1 : d.Items.FindIndex(i => i.Id==next.Id);
                    d.Items.Insert(at < 0 ? d.Items.Count : at, t.Copy());
                });
                ClearMessage(); Refresh(false);
            });
        }
        void SelectButton(Button b, bool active)
        {
            b.Foreground = active ? Brushes.White : Muted;
            b.Background = active ? Paint("#2C342F") : Brushes.Transparent;
            b.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
        void Refresh(bool reset)
        {
            DateTime now = DateTime.Now;
            string today=Item.DateKey(now);
            var pending=Store.Data.Items.Where(t=>!t.Done).ToList();
            var done=Store.Data.Items.Where(t=>t.Done && t.Day==today).ToList();
            int total = pending.Count+done.Count;
            Text("Today", now.Month + "月" + now.Day + "日");
            Text("Week","星期" + "日一二三四五六"[(int)now.DayOfWeek]);
            int late=pending.Count(t=>t.Overdue(now));
            Text("Summary", pending.Count==0 ? (total==0 ? "今天，想完成什么？" : "今天的任务都完成了") :
                "还有 " + pending.Count + " 项待办  ·  " + (late>0 ? late+" 项已逾期" : "今天已完成 "+done.Count+" 项"));
            Text("Ratio", done.Count + "/" + total);
            double angle=total==0 ? 0 : Math.Min(0.99999,(double)done.Count/total) * Math.PI * 2;
            var progress=Get<Path>("Progress");
            double center=((Grid)progress.Parent).Width/2;
            double radius=center-progress.StrokeThickness/2;
            var arc=new PathFigure {StartPoint=new Point(center,center-radius)};
            arc.Segments.Add(new ArcSegment(new Point(center+radius*Math.Sin(angle),center-radius*Math.Cos(angle)),
                new Size(radius,radius),0,angle>Math.PI,SweepDirection.Clockwise,true));
            progress.Data=angle>0 ? new PathGeometry(new[]{arc}) : null;
            string[] captions={"当前  "+total, "未完成  "+pending.Count, "已完成  "+done.Count};
            for (int i=0; i<tabs.Length; i++) { Btn(tabs[i]).Content=captions[i]; SelectButton(Btn(tabs[i]), i==tab); }
            bool invalid=false;
            if (history)
            {
                string q=Get<TextBox>("Search").Text;
                Show("SearchHint",q.Length==0); Show("Dates", scope==3);
                for (int i=0;i<ranges.Length;i++) SelectButton(Btn(ranges[i]), i==scope);
                DateTime? start=Get<DatePicker>("Start").SelectedDate, end=Get<DatePicker>("End").SelectedDate;
                invalid=scope==3 && (!start.HasValue || !end.HasValue || end<start);
                string a=scope==0 ? null : scope==3 ? Item.DateKey(start ?? now) : Item.DateKey(now.AddDays(scope==2?-6:0));
                string b=scope==3 ? Item.DateKey(end ?? now) : today;
                results=invalid ? new List<Item>() : Store.Data.Completed(a,b,q).ToList();
                int pages = Math.Max(1,(results.Count+PageSize-1)/PageSize);
                page=Math.Max(0,Math.Min(page,pages-1));
                visible=results.Skip(page*PageSize).Take(PageSize).ToList();
                Btn("ExportRange").IsEnabled=results.Count>0;
                Show("Pager", pages>1);
                Text("Page",(page+1)+" / "+pages);
                Btn("Prev").IsEnabled=page>0; Btn("Next").IsEnabled=page+1<pages;
            }
            else
            {
                Show("Pager",false);
                visible=tab==1 ? pending : tab==2 ? done : pending.Concat(done).ToList();
            }
            Get<Border>("Composer").IsEnabled=!Store.Locked;
            var rows=Get<StackPanel>("Rows");
            rows.Children.Clear();
            string previous="";
            foreach (Item t in visible)
            {
                if (history && previous != (t.Day ?? "?"))
                {
                    previous=t.Day ?? "?";
                    var title=Label(t.Day==today ? "今天  ·  "+today : t.Day ?? "完成日期未记录",12,Muted);
                    title.Margin=new Thickness(4,6,0,9);
                    rows.Children.Add(title);
                }
                rows.Children.Add(Card(t,now));
            }
            if (rows.Children.Count>0)
                ((Border)rows.Children[rows.Children.Count-1]).Margin=new Thickness(0);
            Show("Empty",visible.Count==0);
            Text("EmptyTitle", Store.Locked ? "数据需要恢复" : invalid ? "日期范围无效" :
                history ? "没有匹配的记录" : tab==2 ? "今天还没有完成记录" : tab==1 ? "没有未完成的任务" : "清单还是空的");
            Text("EmptyHint", Store.Locked ? "打开右上角设置，选择数据文件或备份" : invalid ? "请选择正确的开始和结束日期" :
                history ? "试试其他关键词或日期" : tab==2 ? "点击历史查看以前完成的事项" : "在上方输入待办，按回车添加");
            if (reset) Get<ScrollViewer>("Scroll").ScrollToTop();
            Info();
        }
        public static string DueLabel(Item t, DateTime now)
        {
            DateTime? when=t.Deadline();
            if (!when.HasValue) return "请修正截止时间";
            var d=when.Value;
            string label=d.Date==now.Date ? "今天" : d.Date==now.Date.AddDays(1) ? "明天" :
                d.ToString(d.Year==now.Year ? "M月d日" : "yyyy年M月d日");
            return label+(t.Due.Length>10 ? " "+d.ToString("HH:mm") : "")+(t.Overdue(now) ? " · 已逾期" : " 截止");
        }
        Border Card(Item item, DateTime now)
        {
            var card = new Border { CornerRadius=new CornerRadius(10), Background=Brushes.White, BorderBrush=Paint("#E7E8E3"),
                BorderThickness=new Thickness(1), Padding=new Thickness(4,6,8,6), Margin=new Thickness(0,0,0,6), AllowDrop=true };
            var grid=new Grid();
            foreach (double width in new[]{16d,28d,0d,13d})
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width=width==0 ? new GridLength(1,GridUnitType.Star) : new GridLength(width) });
            card.Child=grid;
            var grip=new Grid { Background=Brushes.Transparent, Cursor=Cursors.SizeNS, ToolTip="上下拖动排序" };
            var dots=new System.Windows.Controls.Primitives.UniformGrid { Columns=2, Width=10, Height=15 };
            for (int i=0;i<6;i++) dots.Children.Add(new Ellipse {Width=2.4, Height=2.4, Fill=Paint("#C1C6BC")});
            grip.Children.Add(dots); grid.Children.Add(grip);
            var circle=new Border { Width=18,Height=18,CornerRadius=new CornerRadius(9),
                Background=item.Done ? Paint("#508264") : Brushes.White, BorderThickness=new Thickness(1.5),
                BorderBrush=item.Done ? Paint("#508264") : Paint("#A9B0A6") };
            if (item.Done) circle.Child=new TextBlock { Text="\uE73E", FontFamily=new FontFamily("Segoe MDL2 Assets"),
                FontSize=12, Foreground=Brushes.White, VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center };
            var check = new Button {Content=circle, Padding=new Thickness(3),ToolTip=item.Done?"恢复未完成":"标记完成"};
            check.Click += (s,e) => Try(()=>Toggle(item));
            Grid.SetColumn(check,1); grid.Children.Add(check);
            var body=new StackPanel { Background=Brushes.Transparent, Margin=new Thickness(4,1,4,1), Cursor=Cursors.Hand,
                Focusable=true, ToolTip="点击查看或编辑" };
            Grid.SetColumn(body,2); grid.Children.Add(body);
            var title=Label(item.Title,14,item.Done && !history ? Muted : Ink);
            if (item.Done && tab==0 && !history) title.TextDecorations=TextDecorations.Strikethrough;
            body.Children.Add(title);
            if (!String.IsNullOrWhiteSpace(item.Notes))
            {
                var note=Label(item.Notes.Trim().Split('\r','\n')[0],12,Muted);
                note.TextWrapping=TextWrapping.NoWrap; note.TextTrimming=TextTrimming.CharacterEllipsis;
                note.Margin=new Thickness(0,2,0,0); body.Children.Add(note);
            }
            if (!String.IsNullOrWhiteSpace(item.Due))
            {
                bool red=item.Overdue(now);
                var due=Label(DueLabel(item,now),11.5, red ? Paint("#BE3B22") : Paint("#666C5D"));
                body.Children.Add(new Border { CornerRadius=new CornerRadius(5), Background=red ? Paint("#FDEAE2") : Paint("#F1F3EC"),
                    Padding=new Thickness(5,1,5,1), Margin=new Thickness(0,4,0,0), HorizontalAlignment=HorizontalAlignment.Left, Child=due });
            }
            if (item.Done)
            {
                var stamp=Label("完成于 " + (item.Finished ?? item.Day ?? "未记录"),11.5,Muted);
                stamp.Margin=new Thickness(0,3,0,0); body.Children.Add(stamp);
            }
            var more=new TextBlock { Text="\uE76C", FontFamily=new FontFamily("Segoe MDL2 Assets"), FontSize=11,
                Foreground=Paint("#A3A99E"),VerticalAlignment=VerticalAlignment.Center, Cursor=Cursors.Hand };
            Grid.SetColumn(more,3); grid.Children.Add(more);
            body.KeyDown += (s,e) => { if (e.Key==Key.Enter) Edit(item); };
            card.MouseLeftButtonUp += (s,e) => { if (!grip.IsMouseOver && !check.IsMouseOver && dragging==null) Edit(item); };
            card.MouseEnter += (s,e) => card.BorderBrush=Paint("#D4C5BA");
            card.MouseLeave += (s,e) => card.BorderBrush=Paint("#E7E8E3");
            Point start=new Point();
            grip.MouseLeftButtonDown += (s,e) => { start=e.GetPosition(Main); grip.CaptureMouse(); e.Handled=true; };
            grip.MouseLeftButtonUp += (s,e) => { grip.ReleaseMouseCapture(); e.Handled=true; };
            grip.MouseMove += (s,e) =>
            {
                if (!grip.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed || (e.GetPosition(Main)-start).Length<5) return;
                grip.ReleaseMouseCapture();
                dragging=item.Id;
                try { DragDrop.DoDragDrop(grip,new DataObject("QingDan.item", item.Id),DragDropEffects.Move); }
                finally { dragging=null; }
            };
            card.DragOver += (s,e) =>
            {
                if (dragging==null) return;
                var source=visible.FirstOrDefault(t=>t.Id==dragging);
                bool ok=source!=null && source.Done==item.Done && (!history || source.Day==item.Day);
                e.Effects=ok ? DragDropEffects.Move : DragDropEffects.None;
                card.BorderBrush=ok ? Accent : Muted;
                var scroll=Get<ScrollViewer>("Scroll");
                double y=e.GetPosition(scroll).Y;
                if (y<24) scroll.LineUp(); else if (y>scroll.ActualHeight-24) scroll.LineDown();
                e.Handled=true;
            };
            card.DragLeave += (s,e) => card.BorderBrush=Paint("#E7E8E3");
            card.Drop += (s,e) =>
            {
                card.BorderBrush=Paint("#E7E8E3");
                var group=visible.Where(t=>t.Done==item.Done && (!history || t.Day==item.Day)).Select(t=>t.Id).ToList();
                if (dragging==item.Id || !group.Contains(dragging)) return;
                Try(()=> { Store.Change(d=>d.Move(group,dragging,item.Id)); Refresh(false); });
            };
            return card;
        }
    }
}
