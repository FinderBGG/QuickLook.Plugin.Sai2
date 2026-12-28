using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;
using QuickLook.Common.Plugin;
class Paired
{
    static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static void Pump()
    {
        var f=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>f.Continue=false));
        Dispatcher.PushFrame(f);
    }
    static Type type;
    static void Measure(string path,int trial)
    {
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();Pump();
        var plugin=(IViewer)Activator.CreateInstance(type);plugin.Init();
        var c=new ContextObject();c.Reset();
        double before=Process.GetCurrentProcess().WorkingSet64/1048576d;
        var sw=new Stopwatch();
        double queued=-1,first=-1,ready=-1;
        c.PropertyChanged+=(s,e)=>{if(e.PropertyName=="IsBusy"&&!c.IsBusy&&first<0)first=sw.Elapsed.TotalMilliseconds;};
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Send,new Action(()=>queued=sw.Elapsed.TotalMilliseconds));
        sw.Start();plugin.Prepare(path,c);
        double prepare=sw.Elapsed.TotalMilliseconds;
        plugin.View(path,c);double returned=sw.Elapsed.TotalMilliseconds;
        var panel=type.GetField("_imagePanel",Flags).GetValue(plugin);
        var complete=panel.GetType().GetField("_complete",Flags);
        do{
            Pump();
            if(!c.IsBusy&& (complete==null||(bool)complete.GetValue(panel))){ready=sw.Elapsed.TotalMilliseconds;break;}
            Thread.Sleep(1);
        }while(sw.ElapsedMilliseconds<30000);
        var image=(BitmapSource)panel.GetType().GetProperty("Source",Flags).GetValue(panel,null);
        if(image==null||first<0||queued<0||ready<0||!image.IsFrozen)throw new Exception("Missing actual image");
        double peak=Process.GetCurrentProcess().PeakWorkingSet64/1048576d;
        if(trial>0)
            Console.WriteLine("{0},{1},{2},{3:F3},{4:F3},{5:F3},{6:F3},{7:F3},{8:F1},{9:F1},{10},{11}",
                type.Assembly.GetName().Version.ToString(3),Path.GetFileNameWithoutExtension(path),trial,prepare,returned,queued,first,ready,before,peak,image.PixelWidth,image.PixelHeight);
        c.Reset();plugin.Cleanup();Pump();
    }
    [STAThread] static int Main(string[] args)
    {
        try{
            Thread.CurrentThread.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            if(!File.Exists(Path.Combine(dir,"portable.lock")))throw new Exception("portable only");
            type=Assembly.LoadFrom(Path.Combine(dir,"QuickLook.Plugin.Sai2.dll")).GetType("QuickLook.Plugin.Sai2.Plugin");
            if(type.Assembly.GetName().Version.Minor==0 && File.Exists(Path.Combine(dir,"SaiThumbs.dll")))
                throw new Exception("omit auto-registration provider for 1.0.0");
            Measure(Path.GetFullPath(args[0]),0);
            for(int n=1;n<=5;n++)Measure(Path.GetFullPath(args[1]),n);
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
