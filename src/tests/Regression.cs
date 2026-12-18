using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QingDan;

class Regression
{
    static string dir;
    static Desk desk;
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    static void CheckCorners()
    {
        var w=desk.Main;
        var hwnd=new WindowInteropHelper(w).Handle;
        const int GWL_EXSTYLE=-20, WS_EX_LAYERED=0x80000, WM_NCHITTEST=0x84, HTLEFT=10;
        Check(w.AllowsTransparency && (GetWindowLongW(hwnd,GWL_EXSTYLE)&WS_EX_LAYERED)!=0,
            "native window supports per-pixel transparency");
        var edge=w.PointToScreen(new Point(2,w.ActualHeight/2));
        int pos=((int)edge.X&0xffff) | ((int)edge.Y<<16);
        Check(SendMessageW(hwnd,WM_NCHITTEST,IntPtr.Zero,new IntPtr(pos)).ToInt32()==HTLEFT,
            "left edge still resizes");
        var scale=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice;
        int width=(int)Math.Round(w.ActualWidth*scale.M11), height=(int)Math.Round(w.ActualHeight*scale.M22);
        var bitmap=new RenderTargetBitmap(width,height,96*scale.M11,96*scale.M22,PixelFormats.Pbgra32);
        bitmap.Render(w);
        int side=(int)Math.Round(14*scale.M11);
        byte[] pixels=new byte[side*side*4];
        foreach(int x in new[]{0,width-side})
        foreach(int y in new[]{0,height-side})
        {
            bitmap.CopyPixels(new Int32Rect(x,y,side,side),pixels,side*4,0);
            int corner=((y==0 ? 0 : side-1)*side+(x==0 ? 0 : side-1))*4;
            bool blended=false;
            for(int i=0;i<pixels.Length;i+=4)
            {
                int alpha=pixels[i+3];
                if (alpha>0 && alpha<255) blended=true;
                if (pixels[i+1]+3 < alpha*0.8) throw new Exception("Dark fringe on rounded border");
            }
            if (pixels[corner+3]!=0 || !blended) throw new Exception("Missing rounded alpha edge");
        }
        Check(true,"transparent and antialiased corners");
    }
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("OK " + message);
    }
    static void Render(Window window, string name)
    {
        window.UpdateLayout();
        var w = (int)window.ActualWidth;
        var h = (int)window.ActualHeight;
        var bitmap = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(window);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file=File.Create(Path.Combine(dir,name+".png"))) png.Save(file);
    }
    static void Press(Button b)
    {
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        desk.Main.UpdateLayout();
    }
    static void Click(string button) { Press(desk.Get<Button>(button)); }
    static void Add(string title)
    {
        desk.Get<TextBox>("Entry").Text=title; Click("Add");
    }
    static T[] Desc<T>(DependencyObject parent) where T : DependencyObject
    {
        return Enumerable.Range(0,VisualTreeHelper.GetChildrenCount(parent)).Select(i=>VisualTreeHelper.GetChild(parent,i))
          .SelectMany(c=>new[]{c}.Concat(Desc<DependencyObject>(c))).OfType<T>().ToArray();
    }
    static void InspectDialog(string name, Action<Window> action)
    {
        desk.Main.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(()=>
        {
            var w=desk.Main.OwnedWindows.Cast<Window>().Single();
            Render(w,name);
            action(w);
        }));
    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            dir=Path.GetFullPath(args[0]);
            string home=Path.Combine(dir,"test-"+Guid.NewGuid().ToString("N"));
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var store=new Storage(home,null);
            using (var fresh=new Desk(store))
                Check(fresh.Main.Width==352 && fresh.Main.Height==470, "compact default");
            store.SavePrefs(new Preferences {Width=426.4, Height=610.4, Left=600, Top=150});
            using (desk=new Desk(store))
            {
                Check(desk.Main.Width==352 && desk.Main.Height==470 && Math.Abs(desk.Main.Left-674.4)<0.01,
                    "upgrade 125 percent display while preserving right edge");
                desk.Main.Show();
                desk.Main.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                Check(desk.Get<Image>("Logo").Source!=null && desk.Main.Icon!=null, "title icon");
                Check(desk.Main.Title=="Tasklet" && Desc<TextBlock>(desk.Get<Grid>("Bar")).Any(t=>t.Text=="Tasklet"),
                    "Tasklet window and header");
                CheckCorners();
                Render(desk.Main,"empty");
                Add("整理本周读书笔记");
                Add("给阳台的绿植浇水");
                Add("确认周末的高铁班次");
                store.Change(doc=>{
                    doc.Items[0].Notes="和家人确认出发时间，再一起订票";
                    doc.Items[0].Due=Item.DateKey(DateTime.Today)+"T18:00";
                    doc.Items[1].Due=Item.DateKey(DateTime.Today.AddDays(-1));
                    doc.Items[2].Toggle(DateTime.Now);
                });
                Click("Done"); Add("完成项目复盘");
                Check(store.Data.Items.Count==4 && desk.Get<StackPanel>("Rows").Children.Count==3,"add and filter");
                Click("All"); Render(desk.Main,"main");
                var rows=desk.Get<StackPanel>("Rows");
                Press(Desc<Button>(rows)[0]);
                Check(store.Data.Items[0].Done,"check");
                Click("Undo"); Check(!store.Data.Items[0].Done,"undo");
                InspectDialog("date",w=>{
                    var buttons=Desc<Button>(w);
                    Press(buttons.Single(b=>b.Content as string=="明天"));
                    Press(buttons.Single(b=>b.Content as string=="确定"));
                });
                Click("Calendar"); Add("安排下周会议");
                Check(store.Data.Items[0].Due==Item.DateKey(DateTime.Today.AddDays(1)),"date");
                Click("History"); Render(desk.Main,"history");
                desk.Get<TextBox>("Search").Text="书";
                Check(desk.Get<StackPanel>("Rows").Children.Count==2,"history search");
                Click("Back");
                InspectDialog("settings",w=>w.Close());
                Click("Settings");
                InspectDialog("edit",w=>{
                    var input=Desc<TextBox>(w).Single(t=>t.AcceptsReturn);
                    input.Text="更新备注";
                    Press(Desc<Button>(w).Single(b=>b.Content as string=="保存"));
                });
                typeof(Desk).GetMethod("Edit",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                    .Invoke(desk,new object[]{store.Data.Items[0]});
                Check(store.Data.Items[0].Notes=="更新备注","edit");
                Click("Mini"); Check(!desk.Main.IsVisible,"collapse");
                var mini=app.Windows.OfType<Window>().Single(w=>w.IsVisible);
                Render(mini,"mini");
                Check(store.Data.Items.Any(item=>!item.Done) && ((Grid)mini.Content).Children.Count==1,
                    "only the mascot is visible with pending tasks");
                Check(Desc<Image>(mini).Single().Source!=null,"original mini icon");
                desk.Restore();
                Click("Hide"); Check(!desk.Main.IsVisible,"tray"); desk.Restore(); Check(desk.Main.IsVisible,"restore");
                desk.Main.Width=desk.Main.MinWidth;
                desk.Main.Height=desk.Main.MinHeight;
                desk.Main.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                Render(desk.Main,"small");
                CheckCorners();
                desk.Exit();
            }
            using (var resized=new Desk(store))
                Check(Math.Abs(resized.Main.Width-310)<1 && Math.Abs(resized.Main.Height-350)<1, "persist manually resized window");
            var reopened=new Storage(home,null);
            Check(!reopened.Locked && reopened.Data.Items.Count==5 && reopened.Data.Items[0].Notes=="更新备注","restart persistence");
            var first=reopened.Data.Items.First().Id;
            var ids=reopened.Data.Items.Select(t=>t.Id).ToList();
            reopened.Change(d=>d.Move(ids,first,ids[2]));
            Check(reopened.Data.Items[2].Id==first,"reorder");
            string csv=Path.Combine(home,"test.csv");
            Storage.Export(csv,new[]{new Item{Title="=1", Notes="a\nb,c"}});
            Check(File.ReadAllText(csv).Contains("\"'=1\""),"escaped csv");
            string old=reopened.FileName;
            reopened.Relocate(Directory.CreateDirectory(Path.Combine(home,"新位置")).FullName);
            Check(File.Exists(old) && new Storage(home,null).FileName==reopened.FileName,"relocate");
            reopened.Change(d=>d.Items.Clear());
            File.WriteAllText(reopened.FileName,"{bad");
            var broken=new Storage(home,null);
            Check(broken.Locked,"damaged data protection");
            broken.Recover(reopened.FileName+".bak");
            Check(broken.Data.Items.Count==5,"restore backup");
            if (args.Length>1 && !String.IsNullOrWhiteSpace(args[1]))
            {
                var imported=new Storage(home+"-import",args[1]);
                Check(!imported.Locked && imported.Data.Imported && imported.Data.Items.Count>0,"read-only legacy import");
                Check(new Storage(home+"-import",args[1]).Data.Items.Count==imported.Data.Items.Count,"no duplicate import");
            }
            Console.WriteLine("PASS");
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
