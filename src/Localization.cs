using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using QuickLook.Common.Helpers;
using QuickLook.Common.Plugin;

namespace QuickLook.Plugin.Sai2;

// A preview can complete after the user switches languages. Keep both captions
// with the result and choose the visible one only on the panel's UI thread.
internal sealed class Caption
{
    internal readonly string English, Chinese;
    internal Caption(string english, string chinese) { English=english; Chinese=chinese; }
    internal string For(bool chinese) => chinese ? Chinese : English;
    public static implicit operator Caption(string text) => text==null ? null : new Caption(text,text);
    public static Caption operator +(Caption a, Caption b) =>
        new Caption(a.English+b.English, a.Chinese+b.Chinese);
    internal static Caption Features(IEnumerable<Caption> items) =>
        new Caption(string.Join(", ",items.Select(x=>x.English)),string.Join("、",items.Select(x=>x.Chinese)));
}

internal static class Diagnostic
{
    // Keep the original exception type for fallback decisions.
    internal static T WithChinese<T>(this T exception,string chinese) where T:Exception
    {
        exception.Data[typeof(Caption)]=chinese;
        return exception;
    }
    internal static Caption Describe(Exception e)
    {
        if (e.Data[typeof(Caption)] is string chinese) return new Caption(e.Message,chinese);
        if (e is System.IO.EndOfStreamException)
            return new Caption("The file ended before all image data could be read.","文件不完整，无法读取全部图像数据。");
        if (e is System.Runtime.InteropServices.COMException)
            return new Caption("Windows could not complete the operation. Try again.","Windows 未能完成操作，请重试。");
        if (e is System.IO.IOException)
            return new Caption("Check the file location, available space and permissions.","请检查文件位置、可用空间和访问权限。");
        if (e is OutOfMemoryException)
            return new Caption("There is not enough memory to complete this operation.","内存不足，无法完成此操作。");
        return new Caption("The operation failed. Try again or reopen the file.","操作失败，请重试或重新打开文件。");
    }
}

internal sealed partial class SaiImagePanel
{
    private bool _chinese;
    private readonly Button _languageButton;
    private Caption _failure;

    internal static bool UseChinese(string preference,CultureInfo uiCulture) =>
        preference=="zh" || (preference!="en" && uiCulture.TwoLetterISOLanguageName=="zh");

    private static bool ReadLanguage()
    {
        string language="auto";
        try { language=SettingHelper.Get("Language","auto",SettingNamespace); }
        catch (Exception) { /* A missing setting must not prevent preview. */ }
        return UseChinese(language,CultureInfo.CurrentUICulture);
    }
    private string T(string en,string zh) => _chinese ? zh : en;
    private string Local(Caption caption) => caption?.For(_chinese);
    private static void Label(Button button,string text)
    {
        button.ToolTip=text;
        AutomationProperties.SetName(button,text);
    }
    private void OnLanguageClick(object sender,RoutedEventArgs e)
    {
        if(_disposed)return;
        _chinese=!_chinese;
        _zoomOverlayTimer.Stop();
        _zoomOverlay.Visibility=Visibility.Collapsed;
        ApplyLanguage();
        try { SettingHelper.Set("Language",_chinese?"zh":"en",SettingNamespace); }
        catch(Exception) {
            ShowStatusOverlay(T("Language preference could not be saved.","无法保存语言设置。"));
        }
    }
    private void ApplyLanguage()
    {
        Label(_copyButton,T("Copy image","复制图像"));
        Label(_saveButton,T("Save as PNG","保存为 PNG"));
        Label(_infoButton,T("Show image details","查看详情"));
        Label(_languageButton,T("Switch to Simplified Chinese","切换到英语"));
        LabelTheme();
        ((TextBlock)_languageButton.Content).Text=T("中","EN");
        _retry.Content=T("Try again","重新读取");
        if(_failure!=null)ShowFailure();
        if(_current!=null)ShowNotice();
        UpdateInfoPanel();
    }
    private void LabelTheme() => Label(_themeButton,_theme==Themes.Dark ?
        T("Switch to light theme","浅色主题") : T("Switch to dark theme","深色主题"));
    private void ShowFailure()
    {
        _message.Text=_error=Local(_failure);
        _contextObject.Title=System.IO.Path.GetFileName(_filePath)+" · "+T("Preview unavailable","无法预览");
    }
    private void ShowNotice()
    {
        _notice.Text=_complete ? Local(_current.Notice) : T("Loading a sharper preview…","正在加载清晰预览…");
        _notice.Visibility=string.IsNullOrEmpty(_notice.Text)?Visibility.Collapsed:Visibility.Visible;
    }
}
