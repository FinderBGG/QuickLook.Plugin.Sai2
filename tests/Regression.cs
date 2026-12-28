using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickLook.Common.Plugin;
using QuickLook.Plugin.Sai2;

partial class Regression
{
    static readonly string dir=AppDomain.CurrentDomain.BaseDirectory;
    static string samples;
    static string FileOf(string name)=>Path.Combine(samples,name+".sai2");
    static int total;
    static readonly CancellationToken ct=CancellationToken.None;
    static readonly BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    static T Get<T>(object o,string key)=>(T)o.GetType().GetField(key,flags).GetValue(o);
    static SaiImagePanel Panel(Plugin p)=>Get<SaiImagePanel>(p,"_imagePanel");
    static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception("FAIL "+label);
        ++total;Console.WriteLine("PASS "+label);
    }
    static void Flush()
    {
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static void Wait(Func<bool> done,int ms=15000)
    {
        var clock=Stopwatch.StartNew();
        do{Flush();if(done())return;Thread.Sleep(1);}while(clock.ElapsedMilliseconds<ms);
        throw new Exception("Timeout waiting for WPF");
    }
    static void Pump(int ms){var sw=Stopwatch.StartNew();do{Flush();Thread.Sleep(2);}while(sw.ElapsedMilliseconds<ms);}
    static byte[] Bytes(BitmapSource b)
    {
        if(b.Format!=PixelFormats.Bgra32)b=new FormatConvertedBitmap(b,PixelFormats.Bgra32,null,0);
        var pixels=new byte[b.PixelWidth*b.PixelHeight*4];b.CopyPixels(pixels,b.PixelWidth*4,0);return pixels;
    }
    static string Hash(byte[] pixels){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(pixels)).Replace("-","");}
    static string Hash(BitmapSource b)=>Hash(Bytes(b));
    static void Close(Plugin v,ContextObject c){c.Reset();v.Cleanup();Flush();}
    static (Plugin,ContextObject) Show(string path)
    {
        var v=new Plugin();var c=new ContextObject();c.Reset();v.Init();v.Prepare(path,c);v.View(path,c);
        Wait(()=>Get<bool>(Panel(v),"_complete")||Get<string>(Panel(v),"_error")!=null);
        if(Panel(v).Source==null)throw new Exception(Get<string>(Panel(v),"_error"));
        return (v,c);
    }
    static void Bench(string name)
    {
        var (warm,wc)=Show(FileOf("A01")); Close(warm,wc);
        for(int trial=1;trial<=5;trial++)
        {
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();Flush();
            double before=Process.GetCurrentProcess().WorkingSet64/1048576.0;
            var path=FileOf(name);
            var p=new Plugin();var c=new ContextObject();c.Reset();
            var watch=new Stopwatch();double queued=-1,first=-1;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Send,new Action(()=>queued=watch.Elapsed.TotalMilliseconds));
            c.PropertyChanged+=(o,e)=>{if(e.PropertyName=="IsBusy"&&!c.IsBusy&&first<0)first=watch.Elapsed.TotalMilliseconds;};
            watch.Start();p.Prepare(path,c);double prepare=watch.Elapsed.TotalMilliseconds;
            p.View(path,c); double returned=watch.Elapsed.TotalMilliseconds;
            var panel=Panel(p);
            Wait(()=>Get<bool>(panel,"_complete")||Get<string>(panel,"_error")!=null);
            double ready=watch.Elapsed.TotalMilliseconds;
            var img=panel.Source;
            if(img==null||!img.IsFrozen||Get<Preview>(panel,"_current").Document==null)throw new Exception("expected native preview");
            double peak=Process.GetCurrentProcess().PeakWorkingSet64/1048576.0;
            Check(first>=0&&queued>=0&&ready>=first&&img.PixelWidth<=4096&&img.PixelHeight<=4096,"complete and bounded "+name+" trial "+trial);
            Console.WriteLine("BENCH {0} trial={1} prepare={2:F3} returned={3:F3} queued={4:F3} first={5:F3} ready={6:F3} beforeMiB={7:F1} peakMiB={8:F1} view={9}x{10}",name,trial,prepare,returned,queued,first,ready,before,peak,img.PixelWidth,img.PixelHeight);
            Close(p,c);img=null;
        }
    }
    static void Images()
    {
        var hashes=File.ReadAllLines(Path.Combine(samples,"reference.txt"));
        for(int n=1;n<=4;n++)
        {
            string path=FileOf("A0"+n);
            for(int i=1;i<=3;i++)
            {
                var doc=new Sai2Document(path,ct);
                var image=doc.Decode(doc.Whole,1,ct);
                Check(image.IsFrozen&&Hash(image)==hashes[n-1],"A0"+n+" full BGRA matches 1.0.0 #"+i);
            }
            var thumb=Thumbnails.Local(path,256);
            Check(thumb!=null&&thumb.IsFrozen&&thumb.PixelWidth==256,"A0"+n+" no-registration embedded thumbnail");
            var (v,c)=Show(path);var panel=Panel(v);
            Check(!c.IsBusy&&Get<Button>(panel,"_saveButton").IsEnabled&&Hash(panel.Source)==hashes[n-1],"A0"+n+" plugin preview");
            var png=Path.Combine(dir,"image.png");
            PngExport.Save(Get<Preview>(panel,"_current"),png,path,ct);
            Check(Hash(ReadPng(png))==hashes[n-1],"A0"+n+" PNG lossless");
            Close(v,c);
        }
    }
    static BitmapSource ReadPng(string path)
    {
        using var file=File.OpenRead(path);return new PngBitmapDecoder(file,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
    }
    static void WriteTests()
    {
        var target=Path.Combine(dir,"image.png");
        string original=Hash(File.ReadAllBytes(target));
        void failure(string name,Action action)
        {
            bool threw=false;try{action();}catch(Exception){threw=true;}
            Check(threw&&Hash(File.ReadAllBytes(target))==original&&Directory.GetFiles(dir,".ql-sai-*.tmp").Length==0,name);
        }
        failure("interrupted encode keeps old PNG",()=>PngExport.Atomic(target,s=>{s.WriteByte(1);throw new IOException("interrupted");},ct));
        failure("zero-length output rejected",()=>PngExport.Atomic(target,s=>{},ct));
        using var source=new CancellationTokenSource();
        failure("cancellation before commit",()=>PngExport.Atomic(target,s=>{s.WriteByte(3);source.Cancel();},source.Token));
        failure("locked destination",()=>{using var hold=File.Open(target,FileMode.Open,FileAccess.Read,FileShare.None);PngExport.Atomic(target,s=>s.WriteByte(5),ct);});
        failure("same path rejected",()=>PngExport.Save(null,target,target,ct));
    }
    static void Large(string name)
    {
        var path=FileOf(name);
        var preview=PreviewLoader.Load(path,ct,null);
        var doc=preview.Document;
        var a=new Sai2Document(FileOf("A01"),ct);
        var tile=Bytes(a.Decode(a.Whole,1,ct));
        var previewBytes=Bytes(preview.Image);
        int step=doc.FitStep(),stride=preview.Image.PixelWidth;
        var expected=Bytes(a.Decode(a.Whole,step,ct));
        for(int y=0;y<preview.Image.PixelHeight;y++)
            for(int x=0;x<stride;x++)for(int k=0;k<4;k++)
                if(previewBytes[(y*stride+x)*4+k]!=expected[((y%(512/step))*(512/step)+x%(512/step))*4+k])throw new Exception("overview mismatch");
        Check(true,name+" overview vs independent tile arrangement step="+step);
        var png=Path.Combine(dir,"large-"+name+".png");
        var t=Stopwatch.StartNew();PngExport.Save(preview,png,path,ct);t.Stop();
        Console.WriteLine("EXPORT {0} ms={1:F1} peakMiB={2:F1}",name,t.Elapsed.TotalMilliseconds,Process.GetCurrentProcess().PeakWorkingSet64/1048576.0);
        var b=ReadPng(png);
        Check(b.PixelWidth==doc.Width&&b.PixelHeight==doc.Height,name+" export resolution");
        int n=0;
        var buf=new byte[tile.Length];
        for(int y=0;y<b.PixelHeight;y+=512)for(int x=0;x<b.PixelWidth;x+=512)
        {
            b.CopyPixels(new Int32Rect(x,y,512,512),buf,2048,0);
            for(int i=0;i<tile.Length;i++)if(buf[i]!=tile[i])throw new Exception("native export mismatch");
            n++;
        }
        Check(true,name+" PNG full BGRA matches original blocks="+n);
        if(name=="grid-8192x4096")
        {
            var original=preview.Original(ct);
            Check(original.PixelWidth==8192&&original.PixelHeight==4096,"copy source is native size");
            original.CopyPixels(new Int32Rect(7680,3584,512,512),buf,2048,0);
            Check(Hash(buf)==Hash(tile),"copy source bottom right");
        }
    }

    [STAThread] static int Main(string[] args)
    {
        try{
            if(!File.Exists(Path.Combine(dir,"portable.lock")))throw new Exception("Expected portably isolated runtime.");
            samples=Path.GetFullPath(args[1]);
            Thread.CurrentThread.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture=System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
            Console.WriteLine("VERSION "+typeof(Plugin).Assembly.GetName().Version+" Common="+typeof(ContextObject).Assembly.GetName().Version);
            switch(args[0])
            {
               case "bench":Bench(args[2]);break;
               case "large":Large(args[2]);break;
               case "images":Images();WriteTests();break;
               case "ui":Ui();break;
               case "legacy":Legacy();break;
               case "language":Language();break;
               case "alpha":Alpha();break;
               case "extended":Extended();break;
               case "rgba":Rgba();break;
               case "dpi":DisplayScale();break;
               case "stress":Stress();break;
               default:throw new Exception("unknown suite");
            }
            Console.WriteLine("DONE "+args[0]+" checks="+total);
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
