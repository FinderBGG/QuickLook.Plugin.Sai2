using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Linq;
using QuickLook.Plugin.Sai2;
using QuickLook.Common.Plugin;
using System.Runtime.CompilerServices;
partial class Regression
{
    static void Rgba()
    {
        foreach(string key in new[]{"rgba-1x1","rgba-257x259","rgba-4099x2077"})
        {
            var file=FileOf(key);
            var view=PreviewLoader.Load(file,ct,null);
            var doc=view.Document;
            var png=Path.Combine(dir,key+".png");
            PngExport.Save(view,png,file,ct);
            var decoded=ReadPng(png);
            Check(decoded.PixelWidth==doc.Width&&decoded.PixelHeight==doc.Height,"RGBA PNG size "+key);
            var pixels=Bytes(decoded);
            for(int y=0;y<doc.Height;y++)for(int x=0;x<doc.Width;x++)
            {
                int i=(x+y*doc.Width)*4;
                bool empty=(x/256+y/256)%3==0;
                int a=empty?0:x/256%2==1?128:255;
                if(pixels[i+3]!=a||(!empty&&(pixels[i]!=15||pixels[i+1]!=75||pixels[i+2]!=201)))
                    throw new Exception("RGBA mismatch "+key+" at "+x+","+y+" "+BitConverter.ToString(pixels,i,4));
            }
            Check(true,"RGBA all pixels including partial tiles "+key);
            Check(view.Image.PixelWidth==Sai2Document.Ceil(doc.Width,doc.FitStep()),"RGBA overview edge "+key);
        }
    }
    static void Extended()
    {
        TestActions();
        TestOverview();
        Rgba();
        var thumb=PreviewLoader.Load(FileOf("thumb-only"),ct,null);
        Check(thumb.Notice!=null&&thumb.Detail.Chinese.Contains("合成图")&&thumb.Detail.English.Contains("composite")&&thumb.Source.English=="SaiThumbs","thumbnail fallback retains primary reason");
        int frames=0;
        var final=PreviewLoader.Load(FileOf("grid-with-thumb"),ct,p=>{
            Check(p.Image.PixelWidth==256&&p.Width==8192,"thumbnail delivered early");
            frames++;
        });
        Check(frames==1&&final.Image.PixelWidth==2048&&final.Width==8192,"quick frame replaced by overview");
        var changed=Path.Combine(dir,"changed.sai2");
        File.Copy(FileOf("grid-8192x4096"),changed,true);
        var before=new Sai2Document(changed,ct);
        File.Copy(FileOf("A02"),changed,true);
        bool superseded=false;
        try{before.Decode(new Int32Rect(0,0,512,512),1,ct);}catch(IOException){superseded=true;}
        Check(superseded,"reject obsolete patch after content change");
    }
    static void TestActions()
    {
        // Exercise the real async save operation with a local path in place of the dialog.
        string path=FileOf("A01"),png=Path.Combine(dir,"save-feedback.png");
        var(v,c)=Show(path);
        var panel=Panel(v);
        var copy=Get<Button>(panel,"_copyButton");
        var save=Get<Button>(panel,"_saveButton");
        var status=Get<TextBlock>(panel,"_zoomOverlayText");
        void Write()
        {
            panel.GetType().GetMethod("Export",flags).Invoke(panel,new object[]{png});
            Check(!save.IsEnabled&&!copy.IsEnabled,"export disables both actions");
            Wait(()=>!Get<bool>(panel,"_exporting"));
        }
        PngExport.Save(Get<Preview>(panel,"_current"),png,path,ct);
        string original=Hash(File.ReadAllBytes(png));
        using(var hold=File.Open(png,FileMode.Open,FileAccess.Read,FileShare.None)){
            Write();
            Check(copy.IsEnabled&&save.IsEnabled&&status.Text.StartsWith("保存失败")&&status.Text.Contains("占用"),"actionable UI feedback on locked PNG");
        }
        Check(original==Hash(File.ReadAllBytes(png)),"failed UI save retained old PNG bytes");
        Write();
        Check(save.IsEnabled&&copy.IsEnabled&&status.Text=="已保存"&&Hash(ReadPng(png))==Hash(panel.Source),"unlock then retry saves expected pixels");
        Close(v,c);
        // Use a changed file to fail before Clipboard.SetImage. Never write to the user's clipboard.
        var sample=Path.Combine(dir,"copy-source.sai2");
        File.Copy(FileOf("grid-8192x4096"),sample,true);
        (v,c)=Show(sample);
        panel=Panel(v);
        var current=Get<Preview>(panel,"_current");
        if(!current.Scaled||current.Document==null)throw new Exception("expected deferred native pixels");
        File.Copy(FileOf("A02"),sample,true);
        if(new FileInfo(sample).Length==current.Document.Revision.Size)throw new Exception("test requires changed file");
        var copyButton=Get<Button>(panel,"_copyButton");
        copyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Wait(()=>!Get<bool>(panel,"_exporting"));
        string message=Get<TextBlock>(panel,"_zoomOverlayText").Text;
        Check(copyButton.IsEnabled&&message.StartsWith("复制失败")&&message.Contains("画布已更新"),"changed source stops copy before clipboard and shows reason");
        Close(v,c);
    }
    static void TestOverview()
    {
        var doc=new Sai2Document(FileOf("A01"),ct);
        var src=Bytes(doc.Decode(doc.Whole,1,ct));
        foreach(int n in new[]{2,4}){
            var small=Bytes(doc.Decode(doc.Whole,n,ct));
            int t=0;
            for(int y=0;y<512;y+=n)for(int x=0;x<512;x+=n)for(int k=0;k<4;k++){
                int sum=0;
                for(int dy=0;dy<n;dy++)for(int dx=0;dx<n;dx++)sum+=src[(512*(y+dy)+x+dx)*4+k];
                if(small[t++]!=(sum+n*n/2)/(n*n))throw new Exception("box reference mismatch");
            }
            Check(true,"overview vs independent native-pixel average step="+n);
        }
        var patch=new Sai2Document.Tile();
        var data=Get<uint[]>(patch,"image");
        data[0]=0xFFFF0000u; data[1]=0x0000FF00u;data[2]=0x000000FFu;data[3]=0x0000FF00u;
        var result=new uint[1];
        patch.Copy(result,1,0,0,2,2,2,2,true);
        Check(result[0]==0x40FF0000u,"transparent neighbors do not tint downsampled red");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference SinglePreview(string name)
    {
        var(v,c)=Show(FileOf(name));var panel=Panel(v);
        var weak=new WeakReference(panel.Source);
        Close(v,c);return weak;
    }
    static void Stress()
    {
        var refs=new List<WeakReference>();
        SinglePreview("A01");Flush();
        long start=Process.GetCurrentProcess().WorkingSet64;
        Console.WriteLine($"STRESS initialMiB={start/1048576.0:F1}");
        for(int i=0;i<24;i++)
        {
            refs.Add(SinglePreview((i%2==0)?"grid-8192x4096":"grid-4096x4096"));
            if(i%4==3)Console.WriteLine($"cycles={i+1} workingMiB={Process.GetCurrentProcess().WorkingSet64/1048576.0:F1} liveBeforeGC={refs.Count(r=>r.IsAlive)}");
        }
        long peak=Process.GetCurrentProcess().PeakWorkingSet64;
        for(int n=0;n<3;n++){Flush();GC.Collect();GC.WaitForPendingFinalizers();Pump(30);}
        int survivors=refs.Count(r=>r.IsAlive);
        Console.WriteLine($"STRESS cycles=24 peakMiB={peak/1048576.0:F1} afterGC={Process.GetCurrentProcess().WorkingSet64/1048576.0:F1} surviving={survivors}");
        Check(survivors==0,"no retained bitmaps after repeated load and cleanup");
    }
}
