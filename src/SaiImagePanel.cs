using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using QuickLook.Common.Helpers;
using QuickLook.Common.Plugin;

namespace QuickLook.Plugin.Sai2;

internal sealed partial class SaiImagePanel : IDisposable
{
    private const string SettingNamespace = "QuickLook.Plugin.Sai2";

    private static readonly Brush DarkCheckerBrush = CreateCheckerBrush(Color.FromRgb(48, 48, 48), Color.FromRgb(76, 76, 76));

    private static readonly Brush LightCheckerBrush = CreateCheckerBrush(Color.FromRgb(234, 234, 234), Color.FromRgb(248, 248, 248));

    private static readonly ControlTemplate ToolbarButtonTemplate = CreateToolbarButtonTemplate();

    private readonly Grid _root;

    private readonly Rectangle _background;

    private readonly Grid _contentHost;

    private readonly Image _image;

    private readonly ScrollViewer _scrollViewer;

    private readonly Border _toolbarContainer;

    private readonly StackPanel _toolbar;

    private readonly Button _copyButton;

    private readonly Button _saveButton;

    private readonly Button _infoButton;

    private readonly Button _themeButton;

    private readonly Border _zoomOverlay;

    private readonly TextBlock _zoomOverlayText;

    private readonly DispatcherTimer _zoomOverlayTimer;

    private readonly Border _infoPanel;

    private readonly TextBlock _infoText;

    private readonly ContextObject _contextObject;

    private readonly string _filePath;

    private Point? _dragInitPos;

    private double _zoomFactor = 1.0;

    private double _zoomToFitFactor = 1.0;

    private bool _zoomToFit = true;

    private Themes _theme;

    public UIElement View => _root;

    public BitmapSource Source => _image.Source as BitmapSource;

    public SaiImagePanel(ContextObject contextObject,string filePath)
    {
        _contextObject=contextObject;
        _filePath=filePath;
        _theme=contextObject.Theme;
        _chinese=ReadLanguage();
        _image = new Image
        {
            Stretch = Stretch.Fill,
            SnapsToDevicePixels = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        RenderOptions.SetEdgeMode(_image, EdgeMode.Unspecified);
        _contentHost = new Grid
        {
            Background = Brushes.Transparent
        };
        _stage.Children.Add(_image);
        _stage.Children.Add(_detail);
        _contentHost.Children.Add(_stage);
        _scrollViewer = new ScrollViewer
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0.0),
            CanContentScroll = false,
            Content = _contentHost,
            Focusable = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        _background = new Rectangle
        {
            Fill = LightCheckerBrush
        };
        _zoomOverlayText = new TextBlock
        {
            FontSize = 16.0, MaxWidth=350, TextWrapping=TextWrapping.Wrap,
            Foreground = Brushes.White,
            FontWeight = FontWeights.SemiBold,
            Text = "100%"
        };
        _zoomOverlay = new Border
        {
            Padding = new Thickness(15.0, 4.0, 15.0, 4.0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(180, 64, 64, 64)),
            CornerRadius = new CornerRadius(5.0),
            Child = _zoomOverlayText,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        _copyButton = CreateToolbarButton("\ue8c8", string.Empty, OnCopyClick);
        _saveButton = CreateToolbarButton("\ue792", string.Empty, OnSaveClick);
        _infoButton = CreateToolbarButton("\ue946", string.Empty, OnInfoClick);
        _themeButton = CreateToolbarButton("\uef1f", string.Empty, OnThemeClick);
        _languageButton = CreateToolbarButton("", "", OnLanguageClick);
        var languageText=(TextBlock)_languageButton.Content;
        languageText.FontFamily=SystemFonts.MessageFontFamily;
        languageText.FontWeight=FontWeights.SemiBold;
        languageText.FontSize=12;
        _toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };
        _toolbar.Children.Add(_copyButton);
        _toolbar.Children.Add(_saveButton);
        _toolbar.Children.Add(_infoButton);
        _toolbar.Children.Add(_themeButton);
        _toolbar.Children.Add(_languageButton);
        _toolbarContainer = new Border
        {
            Margin = new Thickness(0.0, 8.0, 8.0, 0.0),
            Padding = new Thickness(4.0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(8.0),
            Child = _toolbar
        };
        _infoText = new TextBlock
        {
            FontSize = 12.0,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 460.0,
            LineHeight = 18.0
        };
        _infoPanel = new Border
        {
            Margin = new Thickness(0.0, 54.0, 8.0, 8.0),
            Padding = new Thickness(10.0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(8.0),
            Child = new ScrollViewer { Content=_infoText,VerticalScrollBarVisibility=ScrollBarVisibility.Auto },
            Visibility = Visibility.Collapsed,
            MaxWidth = 480.0
        };
        _root = new Grid();
        _root.Children.Add(_background);
        _root.Children.Add(_scrollViewer);
        _root.Children.Add(_zoomOverlay);
        _root.Children.Add(_feedback);
        _root.Children.Add(_notice);
        _root.Children.Add(_toolbarContainer);
        _root.Children.Add(_infoPanel);
        _zoomOverlayTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(850.0)
        };
        _zoomOverlayTimer.Tick += OnZoomOverlayTimerTick;
        _scrollViewer.PreviewMouseWheel += OnPreviewMouseWheel;
        _scrollViewer.MouseLeftButtonDown += OnMouseLeftButtonDown;
        _scrollViewer.MouseLeftButtonUp += OnMouseLeftButtonUp;
        _scrollViewer.MouseMove += OnMouseMove;
        _scrollViewer.MouseDoubleClick += OnMouseDoubleClick;
        _scrollViewer.SizeChanged += OnViewportChanged;
        _scrollViewer.ScrollChanged += OnScrollChanged;
        _image.DpiChanged += OnImageDpiChanged;
        Setup();
        ApplyTheme();
        ApplyLanguage();
        UpdateActionButtonState();
        UpdateInfoPanel();
    }

    public void Dispose()
    {
        if(_disposed)return;
        _disposed=true;
        StopWork();
        ReleaseDrag();
        _image.Source=null;
        _current=null;
        _retry.Click-=Retry;
        _scrollViewer.LostMouseCapture-=LostCapture;
        _zoomOverlayTimer.Stop();
        _zoomOverlayTimer.Tick -= OnZoomOverlayTimerTick;
        _scrollViewer.PreviewMouseWheel -= OnPreviewMouseWheel;
        _scrollViewer.MouseLeftButtonDown -= OnMouseLeftButtonDown;
        _scrollViewer.MouseLeftButtonUp -= OnMouseLeftButtonUp;
        _scrollViewer.MouseMove -= OnMouseMove;
        _scrollViewer.MouseDoubleClick -= OnMouseDoubleClick;
        _scrollViewer.SizeChanged -= OnViewportChanged;
        _scrollViewer.ScrollChanged -= OnScrollChanged;
        _image.DpiChanged -= OnImageDpiChanged;
        _copyButton.Click -= OnCopyClick;
        _saveButton.Click -= OnSaveClick;
        _infoButton.Click -= OnInfoClick;
        _themeButton.Click -= OnThemeClick;
        _languageButton.Click -= OnLanguageClick;
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Source != null)
        {
            double factor = _zoomFactor + _zoomFactor * (double)e.Delta / 120.0 * 0.1;
            Zoom(factor, isToFit: false, showIndicator: true);
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _scrollViewer.CaptureMouse();
        _dragInitPos = e.GetPosition(_scrollViewer);
        Point value = _dragInitPos.Value;
        value.Offset(_scrollViewer.HorizontalOffset, _scrollViewer.VerticalOffset);
        _dragInitPos = value;
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        ReleaseDrag();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragInitPos.HasValue)
        {
            if (e.LeftButton == MouseButtonState.Released)
            {
                ReleaseDrag();
                return;
            }
            Vector vector = _dragInitPos.Value - e.GetPosition(_scrollViewer);
            _scrollViewer.ScrollToHorizontalOffset(vector.X);
            _scrollViewer.ScrollToVerticalOffset(vector.Y);
            e.Handled = true;
        }
    }

    private void OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ResetZoomToFit(showIndicator: true);
    }

    private void OnZoomOverlayTimerTick(object sender, EventArgs e)
    {
        _zoomOverlayTimer.Stop();
        _zoomOverlay.Visibility = Visibility.Collapsed;
    }

    private void OnInfoClick(object sender, RoutedEventArgs e)
    {
        _infoPanel.Visibility = ((_infoPanel.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
        UpdateInfoPanel();
    }

    private void OnThemeClick(object sender, RoutedEventArgs e)
    {
        _theme = ((_theme != Themes.Dark) ? Themes.Dark : Themes.Light);
        if (_contextObject != null)
        {
            _contextObject.Theme = _theme;
        }
        try {SettingHelper.Set("LastTheme", (int)_theme, SettingNamespace);} catch(Exception ex){ShowStatusOverlay(T("Could not save the theme · ","主题未能保存 · ")+Local(PreviewLoader.Reason(ex)));}
        ApplyTheme();
        UpdateInfoPanel();
    }

    private void ApplyTheme()
    {
        bool flag = _theme == Themes.Dark;
        Brush background = new SolidColorBrush(flag ? Color.FromArgb(204, 34, 34, 34) : Color.FromArgb(224, byte.MaxValue, byte.MaxValue, byte.MaxValue));
        Brush background2 = new SolidColorBrush(flag ? Color.FromArgb(214, 26, 26, 26) : Color.FromArgb(235, byte.MaxValue, byte.MaxValue, byte.MaxValue));
        Brush borderBrush = new SolidColorBrush(flag ? Color.FromArgb(70, byte.MaxValue, byte.MaxValue, byte.MaxValue) : Color.FromArgb(40, 0, 0, 0));
        Brush foreground = (flag ? Brushes.White : Brushes.Black);
        _background.Fill = (flag ? DarkCheckerBrush : LightCheckerBrush);
        _toolbarContainer.Background = background;
        _toolbarContainer.BorderBrush = borderBrush;
        _toolbarContainer.BorderThickness = new Thickness(1.0);
        _infoPanel.Background = background2;
        _infoPanel.BorderBrush = borderBrush;
        _infoPanel.BorderThickness = new Thickness(1.0);
        _infoText.Foreground = foreground;
        LabelTheme();
        Button[] array = new Button[] { _copyButton, _saveButton, _infoButton, _themeButton, _languageButton };
        foreach (Button obj in array)
        {
            obj.Background = Brushes.Transparent;
            obj.BorderBrush = Brushes.Transparent;
            obj.Foreground = foreground;
        }
    }

    private void UpdateActionButtonState()
    {
        bool isEnabled = Source != null && _complete && !_exporting;
        _copyButton.IsEnabled = isEnabled;
        _saveButton.IsEnabled = isEnabled;
    }

    private void ShowZoomOverlay()
    {
        ShowStatusOverlay(_zoomFactor<0.1 ? $"{_zoomFactor:P2}" : $"{_zoomFactor:P0}");
    }

    private void ShowStatusOverlay(string text)
    {
        _zoomOverlayTimer.Interval=TimeSpan.FromMilliseconds(text.Length>12?3500:950);
        _zoomOverlayText.Text = text;
        _zoomOverlay.Visibility = Visibility.Visible;
        _zoomOverlayTimer.Stop();
        _zoomOverlayTimer.Start();
    }

    private void ReleaseDrag()
    {
        if(_scrollViewer.IsMouseCaptured)_scrollViewer.ReleaseMouseCapture();
        _dragInitPos = null;
    }

    private Button CreateToolbarButton(string glyph, string tooltip, RoutedEventHandler onClick)
    {
        TextBlock content = new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 13.0,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center
        };
        Button button = new Button
        {
            Width = 28.0,
            Height = 28.0,
            Margin = new Thickness(2.0),
            Padding = new Thickness(0.0),
            Content = content,
            Template = ToolbarButtonTemplate,
            ToolTip = tooltip,
            Cursor = Cursors.Hand
        };
        button.Click += onClick;
        button.MouseEnter += delegate
        {
            button.Background = CreateHoverBrush();
        };
        button.MouseLeave += delegate
        {
            button.Background = Brushes.Transparent;
        };
        button.IsEnabledChanged += delegate
        {
            button.Opacity = (button.IsEnabled ? 1.0 : 0.45);
        };
        return button;
    }

    private Brush CreateHoverBrush()
    {
        return new SolidColorBrush((_theme == Themes.Dark) ? Color.FromArgb(110, byte.MaxValue, byte.MaxValue, byte.MaxValue) : Color.FromArgb(32, 0, 0, 0));
    }

    private static ControlTemplate CreateToolbarButtonTemplate()
    {
        FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border));
        frameworkElementFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6.0));
        frameworkElementFactory.SetBinding(Border.BackgroundProperty, new Binding("Background")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
        });
        frameworkElementFactory.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
        });
        frameworkElementFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1.0));
        FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
        frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        frameworkElementFactory.AppendChild(frameworkElementFactory2);
        return new ControlTemplate(typeof(Button))
        {
            VisualTree = frameworkElementFactory
        };
    }

    private static Brush CreateCheckerBrush(Color primary, Color secondary)
    {
        SolidColorBrush solidColorBrush = new SolidColorBrush(primary);
        SolidColorBrush solidColorBrush2 = new SolidColorBrush(secondary);
        solidColorBrush.Freeze();
        solidColorBrush2.Freeze();
        DrawingBrush drawingBrush = new DrawingBrush(new DrawingGroup
        {
            Children =
            {
                (Drawing)new GeometryDrawing(solidColorBrush, null, new RectangleGeometry(new Rect(0.0, 0.0, 24.0, 24.0))),
                (Drawing)new GeometryDrawing(solidColorBrush2, null, new RectangleGeometry(new Rect(0.0, 0.0, 12.0, 12.0))),
                (Drawing)new GeometryDrawing(solidColorBrush2, null, new RectangleGeometry(new Rect(12.0, 12.0, 12.0, 12.0)))
            }
        });
        drawingBrush.TileMode = TileMode.Tile;
        drawingBrush.Stretch = Stretch.None;
        drawingBrush.Viewbox = new Rect(0.0, 0.0, 24.0, 24.0);
        drawingBrush.ViewboxUnits = BrushMappingMode.Absolute;
        drawingBrush.Viewport = new Rect(0.0, 0.0, 24.0, 24.0);
        drawingBrush.ViewportUnits = BrushMappingMode.Absolute;
        drawingBrush.Freeze();
        return drawingBrush;
    }

    private static string FormatBytes(long bytes)
    {
        string[] array = new string[5] { "B", "KB", "MB", "GB", "TB" };
        double num = bytes;
        int num2 = 0;
        while (num >= 1024.0 && num2 < array.Length - 1)
        {
            num /= 1024.0;
            num2++;
        }
        return $"{num:0.##} {array[num2]}";
    }

    }
