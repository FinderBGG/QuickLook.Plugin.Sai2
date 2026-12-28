using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using QuickLook.Common.Plugin;
using QuickLook.Common.Helpers;

class HostProbe {
 static int checks;
 static void Check(bool b,string msg){if(!b)throw new Exception("FAIL "+msg);checks++;Console.WriteLine("PASS "+msg);}
 const BindingFlags f=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static string dir=AppDomain.CurrentDomain.BaseDirectory;
 static object Field(object o,string name){return o.GetType().GetField(name,f).GetValue(o);}
 static object Prop(object o,string name){return o.GetType().GetProperty(name,f).GetValue(o,null);}
 static void Flush(){
   var frame=new DispatcherFrame();
   Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{frame.Continue=false;}));
   Dispatcher.PushFrame(frame);
 }
 [STAThread] static int Main(string[] args){
  try{
    if(!File.Exists(Path.Combine(dir,"portable.lock")))throw new Exception("Need portable test folder.");
    var host=Assembly.LoadFrom(Path.Combine(dir,"QuickLook.exe"));
    var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
    foreach(var lib in new[]{"Wpf.Ui","Wpf.Ui.Violeta"}){
       var ui=Assembly.LoadFrom(Path.Combine(dir,lib+".dll"));
       foreach(var name in new[]{"ThemesDictionary","ControlsDictionary"}){
          app.Resources.MergedDictionaries.Add((ResourceDictionary)Activator.CreateInstance(ui.GetType(lib+".Markup."+name)));
       }
    }
    app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/QuickLook.Common;component/Styles/ScrollBarStyleDictionary.xaml")});
    var fontRoot=new Uri("pack://application:,,,/QuickLook;component/");
    app.Resources["SegoeMDL2"]=new System.Windows.Media.FontFamily(fontRoot,"./Fonts/#Segoe MDL2 Assets");
    app.Resources["SegoeFluent"]=new System.Windows.Media.FontFamily(fontRoot,"./Fonts/#Segoe Fluent Icons");
    var a=host.GetType("QuickLook.App");
    string data=(string)a.GetField("UserPluginPath",f).GetValue(null);
    if(!Path.GetFullPath(data).StartsWith(dir,StringComparison.OrdinalIgnoreCase))throw new Exception("Nonportable test.");
    Console.WriteLine("HOST v={0} portable={1} Common={2}",host.GetName().Version,data.StartsWith(dir),typeof(ContextObject).Assembly.GetName().Version);
    if(args[0]=="install"){
        var pkg=Path.GetFullPath(args[1]);
        string root=Path.GetFullPath(Path.Combine(dir,"UserData","QuickLook.Plugin"))+Path.DirectorySeparatorChar;
        Check(Path.GetFullPath(data).TrimEnd('\\')+"\\"==root,"portable-only path");
        var inst=Assembly.LoadFrom(Path.Combine(dir,"QuickLook.Plugin.PluginInstaller.dll"));
        var installDir=(string)inst.GetType("QuickLook.Plugin.PluginInstaller.App").GetProperty("UserPluginPath",f).GetValue(null,null);
        Check(Path.GetFullPath(installDir).TrimEnd('\\')+"\\"==root,"installer target isolated");
        var isp=(IViewer)Activator.CreateInstance(inst.GetType("QuickLook.Plugin.PluginInstaller.Plugin"));
        Check(isp.CanHandle(pkg),"recognized .qlplugin");
        var cont=new ContextObject();cont.Reset();
        isp.Prepare(pkg,cont);isp.View(pkg,cont);
        var info=cont.ViewerContent;
        string ns=(string)Field(info,"_namespace");
        Check(ns=="QuickLook.Plugin.Sai2" && ((TextBlock)Field(info,"version")).Text=="Version "+args[2],"metadata "+args[2]);
        Check(((Button)Field(info,"btnInstall")).Visibility==Visibility.Visible,"installation available");
        var job=(System.Threading.Tasks.Task)info.GetType().GetMethod("DoInstall",f).Invoke(info,null);
        job.Start(); if(!job.Wait(10000))throw new TimeoutException(); Flush();
        var target=Path.Combine(data,ns);
        var dll=Path.Combine(target,ns+".dll");
        var version=AssemblyName.GetAssemblyName(dll).Version;
        Check(version.ToString(3)==args[2],"installed "+version);
        Check(File.Exists(Path.Combine(target,"SaiThumbs.dll")),"provider present");
        Check(File.Exists(Path.Combine(target,"QuickLook.Common.dll"))==(args[2]=="1.0.0"),"host library packaging");
        if(args[2]=="1.2.0"){
            var notes=File.ReadAllText(Path.Combine(target,"THIRD-PARTY-NOTICES.txt"));
            Check(notes.Contains("Wunkolo")&&notes.Contains("SaiThumbs")&&notes.Contains("MIT License"),"third-party notices installed");
            var metadata=File.ReadAllText(Path.Combine(target,"QuickLook.Plugin.Metadata.config"));
            Check(metadata.Contains("Preview PaintTool")&&metadata.Contains("预览"),"bilingual installer description");
        }
        Check(!File.Exists(Path.Combine(target,"portable.lock")),"no test flags installed");
        Console.WriteLine("DONE install checks="+checks);return 0;
    }
    var t=host.GetType("QuickLook.PluginManager");
    var mgr=t.GetMethod("GetInstance",f).Invoke(null,null);
    var loaded=(List<IViewer>)Prop(mgr,"LoadedPlugins");
    string path=Path.GetFullPath(args[0]);
    Func<string,IViewer> match=p=>(IViewer)t.GetMethod("FindMatch",f).Invoke(mgr,new object[]{p});
    var v=match(path);
    Console.WriteLine("HOST plugins={0} match={1} viaUserPlugins={2} protoSame={3} repeatSame={4} SAI_ext={5}",loaded.Count,v.GetType(),v.GetType().Assembly.Location.StartsWith(data,StringComparison.OrdinalIgnoreCase),Object.ReferenceEquals(loaded[0],v),Object.ReferenceEquals(v,match(path)),match(Path.ChangeExtension(path,"SAI")).GetType());
    Check(loaded.Count==1&&v.GetType().Assembly.Location.StartsWith(data)&&v.GetType().Assembly.GetName().Version.ToString(3)=="1.2.0","fresh process loads packaged plugin");
    Check(!Object.ReferenceEquals(match(path),v),"normal matching creates separate instances");
    Window w=(Window)Activator.CreateInstance(host.GetType("QuickLook.ViewerWindow"),true);
    var ctx=(ContextObject)Prop(w,"ContextObject");
    Console.WriteLine("VIEWER type={0} min={1}x{2} visible={3}",w.GetType(),w.MinWidth,w.MinHeight,w.IsVisible);
    var container=(ContentControl)Field(w,"container");
    for(int i=0;i<args.Length;i++){
       path=Path.GetFullPath(args[i]);
       ctx.Reset();
       v=match(path);
       w.GetType().GetProperty("Plugin",f).SetValue(w,v,null);
       v.Prepare(path,ctx);v.View(path,ctx);Flush();
       var panel=Field(v,"_imagePanel");
       var deadline=System.Diagnostics.Stopwatch.StartNew();
       while(!(bool)Field(panel,"_complete")&&Field(panel,"_error")==null&&deadline.ElapsedMilliseconds<15000){Flush();System.Threading.Thread.Sleep(1);}
       var scroll=(ScrollViewer)Field(panel,"_scrollViewer");
       var root=(FrameworkElement)ctx.ViewerContent;
       Console.WriteLine("BIND title={0} busy={1} viewerContentBound={2} preferred={3} plugin={4}",w.Title,ctx.IsBusy,Object.ReferenceEquals(container.Content,root),ctx.PreferredSize,v.GetType());
       Check(!ctx.IsBusy&&Object.ReferenceEquals(container.Content,root)&&ctx.Title.Contains("×"),"window bound "+Path.GetFileName(path));
       Action<int,int> layout=(x,y)=>{
          root.Width=x;root.Height=y;
          for(int j=0;j<3;j++){
             root.Measure(new Size(x,y));root.Arrange(new Rect(0,0,x,y));root.UpdateLayout();Flush();
          }
          double target=(double)Field(panel,"_zoomToFitFactor"),actual=(double)Field(panel,"_zoomFactor");
          Check(Math.Abs(target-actual)<0.00001&&scroll.ScrollableWidth<0.5&&scroll.ScrollableHeight<0.5,"window fit "+x+"x"+y);
          Console.WriteLine("HOSTFIT {0} requested={1}x{2} vp={3:F1}x{4:F1} target={5:F6} actual={6:F6} fit={7} excess={8:F1}x{9:F1}",Path.GetFileName(path),x,y,scroll.ViewportWidth,scroll.ViewportHeight,Field(panel,"_zoomToFitFactor"),Field(panel,"_zoomFactor"),Field(panel,"_zoomToFit"),scroll.ScrollableWidth,scroll.ScrollableHeight);
       };
       layout(400,300);layout(900,600);layout(480,240);layout(800,600);
       if(i==0){
          Action dbl=delegate(){scroll.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Control.MouseDoubleClickEvent});root.UpdateLayout();Flush();};
          layout(400,300);dbl();dbl();
          Action<string> print=s=>Console.WriteLine("HOSTEVENT {0} target={1:F6} actual={2:F6} fit={3} excess={4:F1}x{5:F1}",s,Field(panel,"_zoomToFitFactor"),Field(panel,"_zoomFactor"),Field(panel,"_zoomToFit"),scroll.ScrollableWidth,scroll.ScrollableHeight);
          print("before-wheel");
          for(int k=0;k<8;k++){scroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,120){RoutedEvent=UIElement.PreviewMouseWheelEvent});root.UpdateLayout();Flush();}
          print("after-wheel");dbl();print("double1");Check((bool)Field(panel,"_zoomToFit")&&Math.Abs((double)Field(panel,"_zoomFactor")-300d/512)<0.00001,"one double click");dbl();print("double2");
       }
       w.GetType().GetMethod("UnloadPlugin",f).Invoke(w,null);Flush();
       Check(Field(v,"_imagePanel")==null&&ctx.ViewerContent==null&&Prop(w,"Plugin")==null,"unload");
       Console.WriteLine("UNLOAD panelClear={0} contentClear={1} hostRefClear={2}",Field(v,"_imagePanel")==null,ctx.ViewerContent==null,Prop(w,"Plugin")==null);
    }
    w.Close();Console.WriteLine("DONE host checks="+checks);return 0;
  } catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
