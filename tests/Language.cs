using System;
using System.IO;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using QuickLook.Common.Helpers;
using QuickLook.Plugin.Sai2;

partial class Regression
{
    static void Language()
    {
        const string settings="QuickLook.Plugin.Sai2";
        var en=CultureInfo.GetCultureInfo("en-US");
        var zh=CultureInfo.GetCultureInfo("zh-CN");
        Check(!SaiImagePanel.UseChinese("auto",en),"automatic English");
        Check(!SaiImagePanel.UseChinese("auto",CultureInfo.GetCultureInfo("de-DE")),"other languages default to English");
        Check(SaiImagePanel.UseChinese("auto",zh)&&SaiImagePanel.UseChinese("auto",CultureInfo.GetCultureInfo("zh-TW")),"Chinese locale detection");
        Check(!SaiImagePanel.UseChinese("en",zh)&&SaiImagePanel.UseChinese("zh",en),"explicit preference overrides locale");
        var previous=Thread.CurrentThread.CurrentUICulture;
        var saved=SettingHelper.Get("Language","auto",settings);
        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            SettingHelper.Set("Language","auto",settings);
            Thread.CurrentThread.CurrentUICulture=en;
            var (v,c)=Show(FileOf("grid-8192x4096"));
            var panel=Panel(v);
            Button Tool(string key)=>Get<Button>(panel,"_"+key+"Button");
            string Tooltip(string key)=>(string)Tool(key).ToolTip;
            string Label()=>((TextBlock)Tool("language").Content).Text;
            string Info()=>Get<TextBlock>(panel,"_infoText").Text;
            string Status()=>Get<TextBlock>(panel,"_zoomOverlayText").Text;
            var root=(FrameworkElement)c.ViewerContent;
            root.Measure(new Size(800,600));root.Arrange(new Rect(0,0,800,600));root.UpdateLayout();Flush();
            Check(Label()=="中"&&Tooltip("copy")=="Copy image"&&Tooltip("save")=="Save as PNG","English toolbar");
            Check(Tooltip("info")=="Show image details"&&Tooltip("theme").Contains("theme")&&
                AutomationProperties.GetName(Tool("language"))=="Switch to Simplified Chinese","English tooltips and accessible language name");
            Click(Tool("info"));
            Check(Info().Contains("Canvas  8192 × 4096")&&Info().Contains("Preview  2048 × 1024")&&
                Info().Contains("SAI2 embedded composite")&&Info().Contains("PNG  8192 × 4096")&&
                Info().Contains("Modified")&&Info().Contains("Zoom")&&Info().Contains("Theme"),"English metadata and native PNG size");
            var sc=Get<ScrollViewer>(panel,"_scrollViewer");
            for(int n=0;n<30;n++)sc.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,120){RoutedEvent=UIElement.PreviewMouseWheelEvent});
            root.UpdateLayout();Flush();
            var hd=Get<Image>(panel,"_detail");
            Wait(()=>hd.Source!=null);
            var image=panel.Source;var detail=hd.Source;
            double scale=Get<double>(panel,"_zoomFactor");
            Click(Tool("language"));Flush();
            Check(Label()=="EN"&&Tooltip("save")=="保存为 PNG"&&Tooltip("copy")=="复制图像"&&Tooltip("info")=="查看详情","Chinese toolbar");
            Check(Info().Contains("SAI2 内嵌合成图")&&Info().Contains("画布")&&Info().Contains("修改")&&Info().Contains("缩放"),"open details update immediately");
            Check(panel.Source==image&&hd.Source==detail&&Get<double>(panel,"_zoomFactor")==scale,"switch keeps both bitmaps and zoom");
            Check(Thread.CurrentThread.CurrentUICulture.Name==en.Name,"host language unchanged");
            Close(v,c);
            (v,c)=Show(FileOf("A01"));panel=Panel(v);
            Check(Label()=="EN"&&Tooltip("save")=="保存为 PNG","Chinese preference persists on next open");
            Click(Tool("language"));Close(v,c);
            Thread.CurrentThread.CurrentUICulture=zh;
            (v,c)=Show(FileOf("A01"));panel=Panel(v);
            Check(Label()=="中"&&Tooltip("save")=="Save as PNG","English preference persists on next open");
            string file=Path.Combine(dir,"language-test.png");
            var frame=Get<Preview>(panel,"_current");
            PngExport.Save(frame,file,FileOf("A01"),ct);
            void Write(){
                panel.GetType().GetMethod("Export",flags).Invoke(panel,new object[]{file});
                Wait(()=>!Get<bool>(panel,"_exporting"));
            }
            using(var hold=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None)){
                Write();
                Check(Status().StartsWith("Save failed")&&Status().Contains("in use")&&Tool("save").IsEnabled,"English save failure and recovery");
            }
            Write();Check(Status()=="Saved","English confirmation");
            Close(v,c);
            string fileCopy=Path.Combine(dir,"language-test.sai2");
            File.Copy(FileOf("A01"),fileCopy,true);
            using(var hold=File.Open(fileCopy,FileMode.Open,FileAccess.Read,FileShare.None)){
                c.Reset();v.Prepare(fileCopy,c);v.View(fileCopy,c);panel=Panel(v);
                Wait(()=>Get<string>(panel,"_error")!=null);
                var retry=Get<Button>(panel,"_retry");
                Check((string)retry.Content=="Try again"&&Get<string>(panel,"_error").Contains("in use")&&c.Title.Contains("Preview unavailable"),"English locked file");
                Click(Tool("language"));
                Check((string)retry.Content=="重新读取"&&Get<string>(panel,"_error").Contains("占用")&&c.Title.Contains("无法预览"),"Chinese error updates without retry");
                Click(Tool("language"));
            }
            Click(Get<Button>(panel,"_retry"));Wait(()=>Get<bool>(panel,"_complete"));
            Check(panel.Source!=null&&Tool("save").IsEnabled&&Tooltip("copy")=="Copy image","English retry succeeds");
            Close(v,c);
            var noFile=PreviewLoader.Reason(new FileNotFoundException());
            Check(noFile.English.Contains("not found")&&noFile.Chinese.Contains("找不到"),"missing file in both languages");
            var legacy=LayerCase(false,new Layer{Blend="mul "});
            Check(legacy.Notice.English.Contains("Approximate preview")&&legacy.Notice.English.Contains("blend modes")&&legacy.Notice.Chinese.Contains("特殊混合"),"localized SAI layer warnings");
            if(File.Exists(FileOf("thumb-only"))){
                (v,c)=Show(FileOf("thumb-only"));panel=Panel(v);
                Click(Tool("info"));
                Check(Get<TextBlock>(panel,"_notice").Text.Contains("Thumbnail only")&&Info().Contains("no embedded composite"),"English thumbnail fallback and reason");
                Click(Tool("language"));
                Check(Get<TextBlock>(panel,"_notice").Text.Contains("仅缩略图")&&Info().Contains("未保存内嵌合成图"),"Chinese fallback without image reload");
                Close(v,c);
            }
        }
        finally
        {
            Thread.CurrentThread.CurrentUICulture=previous;
            SettingHelper.Set("Language",saved,settings);
        }
    }
}
