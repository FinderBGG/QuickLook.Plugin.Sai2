using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace QuickLook.Plugin.Sai2;

internal sealed partial class SaiImagePanel
{
    private bool _disposed,_complete,_exporting;
    private Preview _current;
    private string _error;
    private CancellationTokenSource _session;
    private int _generation;
    private readonly TextBlock _message=new TextBlock {
        TextWrapping=TextWrapping.Wrap, MaxWidth=360, Foreground=Brushes.White,
        TextAlignment=TextAlignment.Center, FontSize=14
    };
    private readonly Button _retry=new Button {Margin=new Thickness(0,12,0,0),
        HorizontalAlignment=HorizontalAlignment.Center,Padding=new Thickness(18,5,18,5)};
    private readonly Border _feedback=new Border {Background=new SolidColorBrush(Color.FromArgb(220,38,38,38)),
        Padding=new Thickness(18,12,18,12),CornerRadius=new CornerRadius(8),HorizontalAlignment=HorizontalAlignment.Center,
        VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,48,12,12),Visibility=Visibility.Collapsed};
    private readonly TextBlock _notice=new TextBlock {Background=new SolidColorBrush(Color.FromArgb(220,45,45,45)),
        Foreground=Brushes.White,Padding=new Thickness(10,5,10,5),Margin=new Thickness(12,0,12,12),
        HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,Visibility=Visibility.Collapsed,
        TextWrapping=TextWrapping.Wrap, IsHitTestVisible=false};
    private void Setup()
    {
        _retry.Click+=Retry;
        var stack=new StackPanel();
        stack.Children.Add(_message);
        stack.Children.Add(_retry);
        _feedback.Child=stack;
        _scrollViewer.LostMouseCapture+=LostCapture;
    }
    private void Retry(object sender,RoutedEventArgs e)=>Start();
    private void StopWork()
    {
        ++_generation;
        CancelDetail(true);
        _session?.Cancel();
        _session?.Dispose();
        _session=null;
    }
    private void Post(int generation,Action apply)
    {
        var dispatcher=_root.Dispatcher;
        if(dispatcher.HasShutdownStarted)return;
        dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{
            if(!_disposed && generation==_generation) apply();
        }));
    }
    internal void Start()
    {
        if(_disposed)return;
        StopWork();
        _current=null;_image.Source=null;
        _complete=_exporting=false;
        _error=null;_failure=null;
        _zoomToFit=true;
        _contextObject.Title=Path.GetFileName(_filePath);
        _contextObject.IsBusy=true;
        _feedback.Visibility=_notice.Visibility=Visibility.Collapsed;
        UpdateActionButtonState();
        _session=new CancellationTokenSource();
        LoadAsync(_generation,_session.Token);
    }
    private async void LoadAsync(int generation,CancellationToken cancel)
    {
        try
        {
            var preview=await PreviewLoader.Run(()=>PreviewLoader.Load(_filePath,cancel,
                early=>Post(generation,()=>{if(!_complete&&_error==null)SetImage(early,false);})),cancel).ConfigureAwait(false);
            Post(generation,()=>SetImage(preview,true));
        }
        catch(Exception e)
        {
            if(cancel.IsCancellationRequested)return;
            var reason=PreviewLoader.Reason(e);
            Post(generation,()=>{
                _failure=reason;_current=null;_image.Source=null;_complete=false;
                _notice.Visibility=Visibility.Collapsed;
                _feedback.Visibility=Visibility.Visible;ShowFailure();
                _contextObject.IsBusy=false;
                UpdateActionButtonState(); UpdateInfoPanel();
            });
        }
    }
    private void SetImage(Preview frame,bool ready)
    {
        bool keep=_current!=null&&_current.Width==frame.Width&&_current.Height==frame.Height;
        _current=frame;
        _image.Source=frame.Image;
        _complete=ready;
        ShowNotice();
        _contextObject.Title=$"{frame.Width}×{frame.Height}: {Path.GetFileName(_filePath)}";
        _contextObject.IsBusy=false;
        UpdateActionButtonState();
        if(!keep||_zoomToFit)ResetZoomToFit(false);else ScheduleDetail();
        QueueLayout();
        UpdateInfoPanel();
    }
    private void UpdateInfoPanel()
    {
        if(_disposed||_infoPanel.Visibility!=Visibility.Visible)return;
        var text=new StringBuilder();
        text.AppendLine(Path.GetFileName(_filePath));
        if(_current!=null)
        {
            text.AppendLine(T("Canvas  ","画布　")+$"{_current.Width} × {_current.Height}");
            text.AppendLine(T("Preview  ","预览　")+$"{Source.PixelWidth} × {Source.PixelHeight}");
            text.AppendLine(T("Source  ","来源　")+Local(_current.Source));
            if(_current.Notice!=null)text.AppendLine(Local(_current.Notice));
            if(_current.Detail!=null)text.AppendLine(Local(_current.Detail));
            text.AppendLine(T("Zoom  ","缩放　")+$"{_zoomFactor:P2}");
            text.AppendLine(T("PNG  ","PNG　")+$"{(_current.Document!=null?_current.Width:Source.PixelWidth)} × {(_current.Document!=null?_current.Height:Source.PixelHeight)}");
        }
        else text.AppendLine(_error??T("Reading canvas…","正在读取画布…"));
        text.AppendLine(T("Theme  ","主题　")+(_theme==QuickLook.Common.Plugin.Themes.Dark?T("Dark","深色"):T("Light","浅色")));
        try {
            var file=new FileInfo(_filePath);
            text.AppendLine(T("Size  ","大小　")+FormatBytes(file.Length));
            text.AppendLine(T("Modified  ","修改　")+file.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
        }catch(IOException){}catch(UnauthorizedAccessException){}
        text.Append(_filePath);
        _infoText.Text=text.ToString();
    }
    private void OnCopyClick(object sender,RoutedEventArgs e)
    {
        if(!_complete||_exporting||_disposed)return;
        Export(null);
    }
    private void OnSaveClick(object sender,RoutedEventArgs e)
    {
        if(!_complete||_exporting||_disposed)return;
        try
        {
            var dialog=new SaveFileDialog { Title=T("Save as PNG","保存为 PNG"), Filter=T("PNG image|*.png","PNG 图像|*.png"),DefaultExt=".png",AddExtension=true,
                OverwritePrompt=true,FileName=Path.GetFileNameWithoutExtension(_filePath)+".png"};
            int generation=_generation;
            if(dialog.ShowDialog()==true && !_disposed && generation==_generation)
                Export(dialog.FileName);
        }catch(Exception ex){ShowStatusOverlay(T("Could not open the save dialog · ","无法打开保存窗口 · ")+Local(PreviewLoader.Reason(ex)));}
    }
    private async void Export(string target)
    {
        var frame=_current;
        int generation=_generation;
        var cancel=_session.Token;
        _exporting=true;
        UpdateActionButtonState();
        ShowStatusOverlay(target==null?T("Copying…","正在复制…"):T("Saving…","正在保存…"));
        try
        {
            BitmapSource result=await PreviewLoader.Run<BitmapSource>(()=>{
                if(target==null)return frame.Original(cancel);
                PngExport.Save(frame,target,_filePath,cancel);
                return null;
            },cancel).ConfigureAwait(false);
            Post(generation,()=>{
                try
                {
                    if(target==null)Clipboard.SetImage(result);
                    ShowStatusOverlay(target==null?T("Copied","已复制"):T("Saved","已保存"));
                }
                catch(Exception e){ShowStatusOverlay(T("Copy failed · ","复制失败 · ")+Local(PreviewLoader.Reason(e)));}
                finally{_exporting=false;UpdateActionButtonState();}
            });
        }
        catch(Exception e)
        {
            if(cancel.IsCancellationRequested)return;
            var reason=PreviewLoader.Reason(e);
            Post(generation,()=>{_exporting=false;UpdateActionButtonState();ShowStatusOverlay((target==null?T("Copy failed · ","复制失败 · "):T("Save failed · ","保存失败 · "))+Local(reason));});
        }
    }
}
