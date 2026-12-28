using System;
using System.IO;

namespace QuickLook.Plugin.Sai2;

internal readonly struct Stamp
{
    internal readonly long Size;
    internal readonly DateTime Time;
    internal Stamp(string path)
    {
        var info=new FileInfo(path);
        Size=info.Length;
        Time=info.LastWriteTimeUtc;
    }
    internal void Check(string path)
    {
        var now=new Stamp(path);
        if(Size!=now.Size || Time!=now.Time) throw new IOException("The canvas has changed. Reopen the preview.").WithChinese("画布已更新，请重新预览。");
    }
}
