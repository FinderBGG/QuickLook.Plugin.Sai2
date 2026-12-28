using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickLook.Common.Helpers;
using QuickLook.Common.Plugin;

namespace QuickLook.Plugin.Sai2;

public sealed class Plugin : IViewer
{
    public int Priority => 0;
    public void Init() { }
    private SaiImagePanel _imagePanel;
    public bool CanHandle(string path) => !string.IsNullOrWhiteSpace(path) &&
        (path.EndsWith(".sai2",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".sai",StringComparison.OrdinalIgnoreCase)) &&
        !Directory.Exists(path);

    public void Prepare(string path,ContextObject context)
    {
        Cleanup();
        context.Theme=(Themes)SettingHelper.Get("LastTheme",1,"QuickLook.Plugin.Sai2");
        context.PreferredSize=new Size(1200,900);
        if(!path.EndsWith(".sai2",StringComparison.OrdinalIgnoreCase))return;
        try
        {
            // Read only the header. No retained stream or bitmap between Prepare and View.
            using var reader=new BinaryReader(Sai2Document.Open(path));
            Size s=Sai2Document.ReadSize(reader);
            if(s.Width>0&&s.Height>0)context.SetPreferredSizeFit(s,0.8);
        }
        catch(IOException) { } // View retries and displays the relevant read error.
        catch(InvalidDataException) { }
        catch(UnauthorizedAccessException) { }
    }
    public void View(string path,ContextObject context)
    {
        Cleanup();
        context.IsBusy=true;
        context.Title=Path.GetFileName(path);
        _imagePanel=new SaiImagePanel(context,path);
        context.ViewerContent=_imagePanel.View;
        _imagePanel.Start();
    }
    public void Cleanup()
    {
        var old=_imagePanel;
        _imagePanel=null;
        old?.Dispose();
    }
}

internal sealed class Preview
{
    internal readonly BitmapSource Image;
    internal readonly int Width,Height;
    internal readonly Caption Source,Notice,Detail;
    internal readonly Sai2Document Document;
    internal Preview(BitmapSource image,int w,int h,Caption source,Caption notice=null,Sai2Document document=null,Caption detail=null)
    {
        Image=image; Width=w; Height=h; Source=source;Notice=notice;Document=document;Detail=detail;
    }
    internal bool Scaled => Image.PixelWidth!=Width || Image.PixelHeight!=Height;
    internal BitmapSource Original(CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        return Document!=null&&Scaled ? Document.Decode(Document.Whole,1,cancel) : Image;
    }
}

internal static class PreviewLoader
{
    // One decode request per process at a time. A request can use several tile workers.
    private static readonly SemaphoreSlim Gate=new SemaphoreSlim(1);
    internal static Task<T> Run<T>(Func<T> job,CancellationToken token) =>
        Task.Run(() => {
            Gate.Wait(token);
            try{token.ThrowIfCancellationRequested();return job();}
            finally{Gate.Release();}
        },token);

    internal static Caption Reason(Exception e)
    {
        if(e is AggregateException a)e=a.Flatten().InnerExceptions[0];
        if(e is FileNotFoundException||e is DirectoryNotFoundException)return new Caption("Canvas not found. Check whether it was moved or renamed.","找不到画布，请确认文件仍在原位置。");
        if(e is UnauthorizedAccessException)return new Caption("You do not have permission to access this file or folder.","没有权限访问该文件或文件夹。");
        if(e is IOException && ((e.HResult&65535)==32 || (e.HResult&65535)==33))return new Caption("The file is in use. Wait for saving to finish, then try again.","文件正被占用，请等待保存完成后重试。");
        return Diagnostic.Describe(e);
    }
    internal static Preview Load(string path,CancellationToken cancel,Action<Preview> first)
    {
        var stamp=new Stamp(path);
        bool sai2=path.EndsWith(".sai2",StringComparison.OrdinalIgnoreCase);
        Preview result;
        try
        {
            if(sai2)
            {
                var doc=new Sai2Document(path,cancel);
                int step=doc.FitStep();
                if(step>1&&doc.HasThumbnail)
                {
                    try
                    {
                        var thumb=Thumbnails.Local(path,256);
                        if(thumb!=null)first?.Invoke(new Preview(thumb,doc.Width,doc.Height,new Caption("SAI2 quick thumbnail","SAI2 快速缩略图")));
                    }
                    catch(Exception ex) when (!(ex is OperationCanceledException)) { /* optional first frame */ }
                }
                var bitmap=doc.Decode(doc.Whole,step,cancel);
                result=new Preview(bitmap,doc.Width,doc.Height,new Caption("SAI2 embedded composite","SAI2 内嵌合成图"),null,doc);
            }
            else result=Sai1DocumentPreviewLoader.Read(path,cancel,first);
        }
        catch(Exception ex) when (!(ex is OperationCanceledException))
        {
            cancel.ThrowIfCancellationRequested();
            // Never bypass a failed visibility check, or display a stale shell thumbnail for a locked file.
            if(!sai2 || ex is IOException || ex is UnauthorizedAccessException)throw;
            var reason=Reason(ex);
            BitmapSource image=null;
            string via="SaiThumbs";
            try{image=Thumbnails.Local(path,4096);}
            catch(Exception local){reason=reason+(Caption)"\nSaiThumbs · "+Reason(local);}
            if(image==null)
            {
                cancel.ThrowIfCancellationRequested();
                via="Windows Shell";
                try{image=Thumbnails.Shell(path);}
                catch(Exception shell){reason=reason+(Caption)"\nWindows Shell · "+Reason(shell);}
            }
            if(image==null)throw new InvalidDataException(reason.English+"\nNo usable thumbnail was found.",ex)
                .WithChinese(reason.Chinese+"\n未获得可用的缩略图。");
            result=new Preview(image,image.PixelWidth,image.PixelHeight,via,new Caption("Thumbnail only · Open image details for the reason","仅缩略图 · 详见信息"),null,reason);
        }
        cancel.ThrowIfCancellationRequested();
        stamp.Check(path);
        return result;
    }
}
