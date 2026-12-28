using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickLook.Plugin.Sai2;

internal enum WtsAlphaType { Unknown, Rgb, Argb }
internal enum AlphaMode { Auto, Opaque, Straight, Premultiplied }

internal static class BitmapInterop
{
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader {public int Type,Width,Height,RowBytes; public ushort Planes,Depth; public IntPtr Pixels;}
    [DllImport("gdi32.dll",EntryPoint="GetObjectW")] static extern int GetObjectInfo(IntPtr h,int size,out BitmapHeader bmp);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc,IntPtr bitmap,uint first,uint count,[Out] byte[] bits,[In,Out] byte[] info,uint usage);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    internal static BitmapSource CreateBitmapSourceFromHBitmap(IntPtr handle,AlphaMode mode)
    {
        if (GetObjectInfo(handle,Marshal.SizeOf(typeof(BitmapHeader)),out var h)==0 ||
            h.Width<1 || h.Height<1 || (long)h.Width*h.Height>33554432)
            throw new InvalidDataException("The thumbnail dimensions are invalid.").WithChinese("缩略图尺寸无效。");
        byte[] header=new byte[44];
        void Set(int i,int value)=>Buffer.BlockCopy(BitConverter.GetBytes(value),0,header,i,4);
        Set(0,40);Set(4,h.Width);Set(8,-h.Height);Set(12,1+(32<<16));
        var pixels=new byte[h.Width*h.Height*4];
        var dc=CreateCompatibleDC(IntPtr.Zero);
        if(dc==IntPtr.Zero) throw new InvalidOperationException("Could not initialize the thumbnail reader.").WithChinese("无法创建图像上下文。");
        try {
            if(GetDIBits(dc,handle,0,(uint)h.Height,pixels,header,0)!=h.Height)
                throw new InvalidDataException("Could not read the thumbnail.").WithChinese("无法读取缩略图。");
        } finally {DeleteDC(dc);}
        if(h.Depth<32) mode=AlphaMode.Opaque;
        if(mode==AlphaMode.Auto)
        {
            bool anyAlpha=false,anyColor=false,straight=false;
            for(int i=0;i<pixels.Length;i+=4) {
                int a=pixels[i+3];int m=Math.Max(pixels[i],Math.Max(pixels[i+1],pixels[i+2]));
                anyAlpha|=a!=0; anyColor|=m!=0;straight|=m>a;
            }
            mode=(!anyAlpha&&anyColor) ? AlphaMode.Opaque : (straight ? AlphaMode.Straight : AlphaMode.Premultiplied);
        }
        if(mode==AlphaMode.Opaque) for(int i=3;i<pixels.Length;i+=4) pixels[i]=255;
        var format=mode==AlphaMode.Premultiplied ? PixelFormats.Pbgra32 : PixelFormats.Bgra32;
        var bmp=BitmapSource.Create(h.Width,h.Height,96,96,format,null,pixels,h.Width*4);
        bmp.Freeze(); return bmp;
    }
}

internal static class NativeMethods
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr LoadLibrary(string file);
    [DllImport("kernel32.dll",ExactSpelling=true)] internal static extern IntPtr GetProcAddress(IntPtr module,string name);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr hObject);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    internal static extern int SHCreateItemFromParsingName(string file, IntPtr context,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
}
[ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(NativeSize size,uint flags,out IntPtr handle);
}
[StructLayout(LayoutKind.Sequential)]
internal struct NativeSize { public int Width,Height; }

internal static class Thumbnails
{
    // The co-located provider is loaded once, without touching registry associations.
    private static readonly Lazy<IntPtr> Module=new Lazy<IntPtr>(()=>NativeMethods.LoadLibrary(
        Path.Combine(Path.GetDirectoryName(typeof(Thumbnails).Assembly.Location),"SaiThumbs.dll")));
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetFactory(ref Guid classId,ref Guid iid,out IntPtr ptr);

    internal static BitmapSource Local(string file,int edge)
    {
        var mod=Module.Value;
        if(mod==IntPtr.Zero) return null;
        var p=NativeMethods.GetProcAddress(mod,"DllGetClassObject");
        if(p==IntPtr.Zero) return null;
        var create=(GetFactory)Marshal.GetDelegateForFunctionPointer(p,typeof(GetFactory));
        var classId=new Guid(file.EndsWith(".sai2",StringComparison.OrdinalIgnoreCase)?
            "A7E68441-D892-40FA-B782-5144380A0875":"35788B9B-04AB-4B75-AB3A-1ED403AFC746");
        var iid=typeof(IClassFactory).GUID;
        IntPtr raw=IntPtr.Zero,bitmap=IntPtr.Zero;
        IClassFactory factory=null;object instance=null;
        try
        {
            if(create(ref classId,ref iid,out raw)<0 || raw==IntPtr.Zero) return null;
            factory=(IClassFactory)Marshal.GetTypedObjectForIUnknown(raw,typeof(IClassFactory));
            Guid unk=new Guid("00000000-0000-0000-C000-000000000046");
            factory.CreateInstance(null,ref unk,out instance);
            ((IInitializeWithFile)instance).Initialize(file,0);
            ((IThumbnailProvider)instance).GetThumbnail((uint)edge,out bitmap,out var mode);
            if(bitmap==IntPtr.Zero) return null;
            return BitmapInterop.CreateBitmapSourceFromHBitmap(bitmap,mode==WtsAlphaType.Rgb?
                AlphaMode.Opaque:mode==WtsAlphaType.Argb?AlphaMode.Straight:AlphaMode.Auto);
        }
        finally
        {
            if(bitmap!=IntPtr.Zero)NativeMethods.DeleteObject(bitmap);
            if(instance!=null && Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);
            if(factory!=null && Marshal.IsComObject(factory))Marshal.ReleaseComObject(factory);
            if(raw!=IntPtr.Zero)Marshal.Release(raw);
        }
    }
    internal static BitmapSource Shell(string path)
    {
        var iid=typeof(IShellItemImageFactory).GUID;
        IShellItemImageFactory factory=null;
        IntPtr h=IntPtr.Zero;
        try
        {
            if(NativeMethods.SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out factory)!=0||factory==null) return null;
            if(factory.GetImage(new NativeSize{Width=4096,Height=4096},9,out h)!=0 || h==IntPtr.Zero) return null;
            return BitmapInterop.CreateBitmapSourceFromHBitmap(h,AlphaMode.Auto);
        }
        finally {if(h!=IntPtr.Zero) NativeMethods.DeleteObject(h); if(factory!=null)Marshal.ReleaseComObject(factory);}
    }
}
