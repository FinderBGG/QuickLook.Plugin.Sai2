using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickLook.Common.Plugin;
using QuickLook.Plugin.Sai2;

partial class Regression
{
    static void DisplayScale()
    {
        foreach(int scale in new[]{1,2})
        {
            var (v,c)=Show(FileOf("grid-8192x4096"));
            var panel=Panel(v);
            var root=(FrameworkElement)c.ViewerContent;
            // Construct the scroll viewer's visual template before simulating a monitor change.
            root.Measure(new Size(800,600));root.Arrange(new Rect(0,0,800,600));root.UpdateLayout();Flush();
            System.Windows.Media.VisualTreeHelper.SetRootDpi(root,new DpiScale(scale,scale));
            for(int k=0;k<3;k++){
                root.Measure(new Size(1280,720));root.Arrange(new Rect(0,0,1280,720));root.UpdateLayout();Flush();
            }
            double dpi=System.Windows.Media.VisualTreeHelper.GetDpi(Get<Canvas>(panel,"_stage")).DpiScaleX;
            double rootDpi=System.Windows.Media.VisualTreeHelper.GetDpi(root).DpiScaleX;
            double fit=Get<double>(panel,"_zoomFactor");
            Console.WriteLine("DPI requested={0} root={1} stage={2} fit={3}",scale,rootDpi,dpi,fit);
            Check(fit==1280d/8192&&dpi==scale&&rootDpi==scale,"fit at simulated DPI "+scale*96);
            var patch=Get<Image>(panel,"_detail");
            if(scale==2)Wait(()=>patch.Source!=null);else Pump(180);
            Console.WriteLine("DETAIL rect={0} step={1} px={2} vp={3},{4}",Get<Int32Rect>(panel,"_detailRect"),Get<int>(panel,"_detailStep"),
                (patch.Source as BitmapSource)?.PixelWidth,Get<ScrollViewer>(panel,"_scrollViewer").ViewportWidth,Get<ScrollViewer>(panel,"_scrollViewer").ViewportHeight);
            Check(scale==1 ? patch.Source==null :
                Get<int>(panel,"_detailStep")==2&&((BitmapSource)patch.Source).PixelWidth==4096&&
                ((BitmapSource)patch.Source).PixelHeight==2048&&Get<Int32Rect>(panel,"_detailRect")==new Int32Rect(0,0,8192,4096),
                "detail density at simulated DPI "+scale*96);
            if(scale==2){
                System.Windows.Media.VisualTreeHelper.SetRootDpi(root,new DpiScale(1,1));Flush();
                Wait(()=>patch.Source==null);
                Check(Get<Image>(panel,"_image").Clip==null&&Get<double>(panel,"_zoomFactor")==fit,
                    "return to 96 DPI at unchanged window size removes detail and clip");
            }
            Close(v,c);
        }
    }
    static void Ui()
    {
        var (v,c)=Show(FileOf("A01"));
        var panel=Panel(v);
        string firstHash=Hash(panel.Source);
        var reference=new Sai2Document(FileOf("A02"),ct);
        string secondHash=Hash(reference.Decode(reference.Whole,1,ct));
        FrameworkElement root=null;ScrollViewer sc=null;
        void Layout(int x,int y)
        {
            panel=Panel(v);
            sc=Get<ScrollViewer>(panel,"_scrollViewer");
            root=(FrameworkElement)c.ViewerContent;
            for(int i=0;i<3;i++){
                root.Measure(new Size(x,y));root.Arrange(new Rect(0,0,x,y));root.UpdateLayout();Flush();
            }
        }
        void Load(string path)
        {
            c.Reset();v.Cleanup();v.Prepare(path,c);v.View(path,c);
            Wait(()=>Get<bool>(Panel(v),"_complete")||Get<string>(Panel(v),"_error")!=null);
            panel=Panel(v);
        }
        double factor()=>Get<double>(panel,"_zoomFactor");
        void Fit(double expected,string msg)
        {
            Console.WriteLine($"FIT {factor():F6} target={expected:F6} scroll={sc.ScrollableWidth:F3},{sc.ScrollableHeight:F3}");
            Check(Get<bool>(panel,"_zoomToFit")&&Math.Abs(factor()-expected)<0.00001&&sc.ScrollableWidth<.5&&sc.ScrollableHeight<.5,msg);
        }
        void Wheel(int amount)
        {
            sc.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,amount){RoutedEvent=UIElement.PreviewMouseWheelEvent});root.UpdateLayout();Flush();
        }
        void Double()
        {
            sc.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Control.MouseDoubleClickEvent});root.UpdateLayout();Flush();
        }
        Check(v.CanHandle("x.SaI2")&&v.CanHandle("y.SAI")&&!v.CanHandle("z.sai2.bak")&&!v.CanHandle(null)&&!v.CanHandle("z.png"),"name filters");
        string folder=Path.Combine(dir,"folder.sai2");Directory.CreateDirectory(folder);
        Check(!v.CanHandle(folder),"directory rejected");
        Layout(400,300);Fit(300.0/512,"initial");
        Layout(900,600);Fit(1,"expand");
        Layout(480,240);Fit(240.0/512,"shrink");
        Layout(800,600);Fit(1,"expand again");
        Layout(400,300);Fit(300.0/512,"repeated resize");
        for(int i=0;i<8;i++)Wheel(120);
        Check(factor()>1,"zoom >100%");
        double manual=factor();
        Layout(600,400);Check(Math.Abs(factor()-manual)<1e-6,"resize preserves manual zoom");
        Layout(400,300);Double();Fit(300.0/512,"single double-click restores fit");
        for(int i=0;i<6;i++)Wheel(120);
        Check(factor()==1.0,"wheel still snaps at 100 percent");
        Double();Fit(300.0/512,"restore from 100 percent");
        Wheel(-120); Double(); Fit(300.0/512,"restore from below fit");
        var oldTheme=c.Theme;
        Get<Button>(panel,"_themeButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Get<Button>(panel,"_infoButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(c.Theme!=oldTheme&&Get<TextBlock>(panel,"_infoText").Text.Contains("512"),"theme and details");
        var timer=Get<DispatcherTimer>(panel,"_zoomOverlayTimer");
        var theme=c.Theme;
        Load(FileOf("grid-10240x512"));Layout(800,600);Fit(800.0/10240,"panorama <10%");
        Check(c.Theme==theme&&!timer.IsEnabled,"theme persisted and timer stopped");
        Load(FileOf("grid-512x8192"));Layout(800,600);Fit(600.0/8192,"portrait <10%");
        Load(FileOf("grid-8192x4096"));Layout(800,600);Fit(800.0/8192,"8k window");
        for(int i=0;i<30;i++)Wheel(120);
        Wait(()=>Get<Image>(panel,"_detail").Source!=null);
        var hd=Get<Image>(panel,"_detail");
        var box=Get<Int32Rect>(panel,"_detailRect");
        Check(Get<int>(panel,"_detailStep")==1&&box.Width<8192&&box.Height<4096&&Get<Image>(panel,"_image").Clip!=null,"native ROI with alpha exclusion");
        var doc=Get<Preview>(panel,"_current").Document;
        Check(Hash((BitmapSource)hd.Source)==Hash(doc.Decode(box,1,ct)),"ROI pixels");
        sc.ScrollToRightEnd();sc.ScrollToBottom();root.UpdateLayout();Flush();
        Wait(()=>{var b=Get<Int32Rect>(panel,"_detailRect");return b.X+b.Width==8192&&b.Y+b.Height==4096;});
        Check(true,"pan requests bottom right");
        Double();Fit(800.0/8192,"8k reset");
        Check(hd.Source==null&&Get<Image>(panel,"_image").Clip==null,"patch removed");
        string busy=Path.Combine(dir,"busy.sai2");
        File.Copy(FileOf("A01"),busy,true);
        using(var hold=File.Open(busy,FileMode.Open,FileAccess.Read,FileShare.None))
        {
            Load(busy);Layout(600,400);
            Check(c.PreferredSize.Width>0&&c.PreferredSize.Height>0&&!c.IsBusy&&panel.Source==null&&!Get<Button>(panel,"_copyButton").IsEnabled&&
                  !Get<Button>(panel,"_saveButton").IsEnabled&&Get<string>(panel,"_error").Contains("占用"),"busy reason,size,disabled actions");
        }
        Get<Button>(panel,"_retry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Wait(()=>Get<bool>(panel,"_complete"));
        string before=Hash(panel.Source);
        Check(before==firstHash,"unlock plus retry");
        Close(v,c);
        File.Copy(FileOf("A02"),busy,true);Load(busy);
        Check(Hash(panel.Source)==secondHash&&secondHash!=firstHash,"same path replaced after cleanup");
        v.Prepare(busy,c);File.Copy(FileOf("A01"),busy,true);v.View(busy,c);
        Wait(()=>Get<bool>(Panel(v),"_complete"));
        Check(Hash(Panel(v).Source)==before,"replace between Prepare and View");
        for(int i=0;i<12;i++)
        {
            var pth=FileOf(i%2==0?"grid-8192x4096":"A02");
            v.Prepare(pth,c);v.View(pth,c);Pump(3);
        }
        Load(FileOf("A01"));Pump(300);
        Check(Hash(panel.Source)==before&&c.Title.Contains("A01")&&!c.IsBusy,"rapid switch keeps newest");
        string path=FileOf("grid-8192x4096");
        v.Prepare(path,c);v.View(path,c);Pump(5);
        var closing=Panel(v);Close(v,c);v.Cleanup();Pump(250);
        Check(Panel(v)==null&&c.ViewerContent==null&&closing.Source==null,"in-flight cleanup and duplicate cleanup");
        using(var locked=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None))Check(true,"no retained file lock");
    }
}
