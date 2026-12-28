using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;

namespace QuickLook.Plugin.Sai2;

internal sealed partial class SaiImagePanel
{
    private readonly Canvas _stage=new Canvas {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    private readonly Image _detail=new Image {IsHitTestVisible=false,Stretch=Stretch.Fill};
    private Int32Rect _detailRect;
    private int _detailStep;
    private CancellationTokenSource _refine;
    private bool _pendingLayout;
    private void LostCapture(object sender,MouseEventArgs e)=>_dragInitPos=null;
    private void OnImageDpiChanged(object sender,DpiChangedEventArgs e)=>QueueLayout();
    private void OnViewportChanged(object sender,SizeChangedEventArgs e)=>QueueLayout();
    private void OnScrollChanged(object sender,ScrollChangedEventArgs e)
    {
        if(e.ViewportWidthChange!=0||e.ViewportHeightChange!=0)QueueLayout();
        else if(e.HorizontalChange!=0||e.VerticalChange!=0)ScheduleDetail();
    }
    private void QueueLayout()
    {
        if(_disposed||_pendingLayout)return;
        _pendingLayout=true;
        _root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            _pendingLayout=false;if(_disposed||Source==null)return;
            UpdateZoomToFitFactor();
            if(_zoomToFit&&Math.Abs(_zoomFactor-_zoomToFitFactor)>1e-8)Zoom(_zoomToFitFactor,true,false);
            else ScheduleDetail();
        }));
    }
    private void UpdateZoomToFitFactor()
    {
        // Fit against the entire content area, ignoring bars left over from a manual zoom.
        double w=_scrollViewer.ActualWidth,h=_scrollViewer.ActualHeight;
        _zoomToFitFactor=(_current==null||w<=0||h<=0) ? 1.0 :
            Math.Min(1.0,Math.Min(w/_current.Width,h/_current.Height));
    }
    private void ResetZoomToFit(bool showIndicator)
    {
        UpdateZoomToFitFactor();
        Zoom(_zoomToFitFactor,true,showIndicator);
    }
    private void Zoom(double factor,bool isToFit,bool showIndicator)
    {
        if(_disposed||Source==null)return;
        if(!isToFit)
        {
            bool crosses(double boundary)=>(_zoomFactor-boundary)*(factor-boundary)<0;
            if(crosses(_zoomToFitFactor)){factor=_zoomToFitFactor;isToFit=true;}
            else if(crosses(1.0))factor=1.0;
            factor=Math.Min(10,Math.Max(Math.Min(_zoomToFitFactor,0.1),factor));
        }
        double old=Math.Max(0.0000001,_zoomFactor);
        var point=isToFit?new Point():Mouse.GetPosition(_stage);
        var screen=isToFit?new Point():Mouse.GetPosition(_scrollViewer);
        CancelDetail(true);
        _zoomToFit=isToFit;_zoomFactor=factor;
        _stage.Width=_image.Width=_current.Width*factor;
        _stage.Height=_image.Height=_current.Height*factor;
        _scrollViewer.ScrollToHorizontalOffset(isToFit?0:Math.Max(0,point.X/old*factor-screen.X));
        _scrollViewer.ScrollToVerticalOffset(isToFit?0:Math.Max(0,point.Y/old*factor-screen.Y));
        ScheduleDetail();
        UpdateInfoPanel();
        if(showIndicator)ShowZoomOverlay();
    }
    private void CancelDetail(bool clear)
    {
        _refine?.Cancel();_refine?.Dispose();_refine=null;
        if(clear){_detail.Source=null;_detailRect=Int32Rect.Empty;_image.Clip=null;}
    }
    private void ScheduleDetail()
    {
        if(_disposed||!_complete||_current?.Document==null||!_current.Scaled)return;
        var doc=_current.Document;
        double density=_zoomFactor*VisualTreeHelper.GetDpi(_stage).DpiScaleX;
        int step=1;
        while(step<doc.FitStep()&&density*step<=0.5)step*=2;
        if(step>=doc.FitStep()){CancelDetail(true);return;}
        double w=_scrollViewer.ViewportWidth,h=_scrollViewer.ViewportHeight;
        if(w<=0 || h<=0)return;
        // The fit view always covers the entire canvas. A transform obtained between
        // Measure and Arrange can still contain the old centering offset after a resize.
        var rect=doc.Whole;
        if(!_zoomToFit)
        {
            double x=_scrollViewer.HorizontalOffset,y=_scrollViewer.VerticalOffset;
            int startX=Math.Max(0,(int)(x/_zoomFactor)/256*256-256);
            int startY=Math.Max(0,(int)(y/_zoomFactor)/256*256-256);
            int endX=Math.Min(doc.Width,(int)Math.Ceiling((x+w)/_zoomFactor/256)*256+256);
            int endY=Math.Min(doc.Height,(int)Math.Ceiling((y+h)/_zoomFactor/256)*256+256);
            if(endX<=startX||endY<=startY)return;
            rect=new Int32Rect(startX,startY,endX-startX,endY-startY);
        }
        while((long)Sai2Document.Ceil(rect.Width,step)*Sai2Document.Ceil(rect.Height,step)>9000000 && step<doc.FitStep())step*=2;
        if(step>=doc.FitStep()){CancelDetail(true);return;}
        CancelDetail(false);
        if(_detailRect==rect&&_detailStep==step&&_detail.Source!=null)return;
        _refine=new CancellationTokenSource();
        RefineAsync(doc,rect,step,_refine.Token,_generation);
    }
    private async void RefineAsync(Sai2Document doc,Int32Rect rect,int step,CancellationToken token,int generation)
    {
        try
        {
            await Task.Delay(85,token).ConfigureAwait(false);
            var image=await PreviewLoader.Run(()=>doc.Decode(rect,step,token),token).ConfigureAwait(false);
            Post(generation,()=>{
                if(token.IsCancellationRequested)return;
                var box=new Rect(rect.X*_zoomFactor,rect.Y*_zoomFactor,rect.Width*_zoomFactor,rect.Height*_zoomFactor);
                _detail.Source=image;
                _detail.Width=box.Width;_detail.Height=box.Height;
                Canvas.SetLeft(_detail,box.X);Canvas.SetTop(_detail,box.Y);
                // Exclude the patch from the overview so translucent pixels are painted only once.
                _image.Clip=new CombinedGeometry(GeometryCombineMode.Exclude,
                    new RectangleGeometry(new Rect(0,0,_image.Width,_image.Height)),new RectangleGeometry(box));
                _detailRect=rect;_detailStep=step;
            });
        }
        catch(Exception ex)
        {
            if(token.IsCancellationRequested)return;
            var reason=PreviewLoader.Reason(ex);
            Post(generation,()=>{if(!token.IsCancellationRequested)ShowStatusOverlay(T("Could not load finer detail · ","局部高清更新失败 · ")+Local(reason));});
        }
    }
}
