using System;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using QuickLook.Plugin.Sai2;

partial class Regression
{
    // Raw, in-memory document entries. The real parser, visibility, raster and thumbnail code runs unmodified.
    private sealed class Layer
    {
        public int Type=3,Opacity=100,Group=0;
        public byte R=214,B=4,A=255;
        public bool Visible=true,Clip=false;
        public string Blend="norm";
        public byte[] Data(int id)
        {
            using var m=new MemoryStream();
            using var w=new BinaryWriter(m);
            w.Write(Type);w.Write(id);w.Write(0);w.Write(0);w.Write(32);w.Write(32);w.Write(0);
            w.Write((byte)Opacity);w.Write(Visible);w.Write(false);w.Write(Clip);w.Write((byte)0);
            w.Write(Encoding.ASCII.GetBytes(new string(Blend.Reverse().ToArray())));
            if(Group!=0){w.Write(Encoding.ASCII.GetBytes("difp"));w.Write(4);w.Write(Group);}
            w.Write(0);w.Write((byte)1);
            foreach(byte value in new byte[]{B,0,R,A}){
                w.Write((short)16);
                for(int i=0;i<8;i++){w.Write((byte)129);w.Write(value);}
            }
            w.Write(new byte[8]);return m.ToArray();
        }
    }
    static Preview LayerCase(bool thumb,params Layer[] layers)
    {
        var entries=new Dictionary<string,byte[]>();
        byte[] canvas=new byte[12];canvas[4]=32;canvas[8]=32;
        entries["canvas"]=canvas;
        using var m=new MemoryStream();
        using var w=new BinaryWriter(m);
        w.Write(layers.Length);
        for(int i=0;i<layers.Length;i++){
            var layer=layers[i];w.Write(i+1);w.Write((short)layer.Type);w.Write((short)0);
            entries[$"/layers/{i+1:x8}"]=layer.Data(i+1);
        }
        entries["laytbl"]=m.ToArray();
        if(thumb){
            byte[] b=new byte[16];b[0]=b[4]=1;Buffer.BlockCopy(BitConverter.GetBytes(842222914),0,b,8,4);
            b[12]=55;b[13]=99;b[14]=77;b[15]=255;entries["thumbnail"]=b;
        }
        return Sai1DocumentPreviewLoader.Compose((key,limit)=>entries.TryGetValue(key,out var data)?data.Take(limit).ToArray():null,ct,null);
    }
    static void Legacy()
    {
        bool All(Preview f,byte b,byte g,byte r,byte a=255)
        {
            var p=Bytes(f.Image);
            for(int i=0;i<p.Length;i+=4)if(p[i]!=b||p[i+1]!=g||p[i+2]!=r||p[i+3]!=a)return false;
            return true;
        }
        bool Blank(Preview f)=>All(f,255,255,255)&&f.Image.PixelWidth==32;
        Check(All(LayerCase(false,new Layer()),4,0,214),"raster visible, 1024 correct");
        Check(Blank(LayerCase(true,new Layer{Visible=false})),"hidden only ignores stale thumbnail");
        Check(Blank(LayerCase(false,new Layer{Type=8,Visible=false},new Layer{Group=1})),"hidden group");
        Check(Blank(LayerCase(false,new Layer{Type=8,Opacity=0},new Layer{Group=1})),"group opacity zero");
        Check(Blank(LayerCase(false,new Layer{Type=8,Visible=false},new Layer{Type=8,Group=1},new Layer{Group=2})),"nested hidden group");
        Check(Blank(LayerCase(false,new Layer{Opacity=0})),"zero alpha");
        Check(All(LayerCase(false,new Layer(),new Layer{R=0,Visible=false}),4,0,214),"hidden on top");
        Check(Blank(LayerCase(false,new Layer{Clip=true})),"clip with no base");
        Check(Blank(LayerCase(false,new Layer{Visible=false},new Layer{Clip=true})),"hidden clipping base");
        Check(All(LayerCase(false,new Layer{R=128,B=0,A=128},new Layer{Clip=true,R=0,B=255}),255,127,127),"clip respects 50 percent coverage");
        Check(All(LayerCase(false,new Layer{Type=8,Opacity=50},new Layer{Group=1}),129,127,234),"parent opacity preserved");
        foreach(var feature in new[]{new Layer{Type=6},new Layer{Type=5},new Layer{Blend="mul "},new Layer{Clip=true}})
        {
            var f=LayerCase(true,new Layer(),feature);
            Check(f.Image.PixelWidth==1&&All(f,55,99,77)&&f.Notice!=null,"embedded composition selected for "+feature.Type+" "+feature.Blend+" clip="+feature.Clip);
        }
        Check(LayerCase(false,new Layer{Blend="mul "}).Notice.Chinese.Contains("近似"),"special blend explicit approximation");
        foreach(int type in new[]{5,6})
        {
            bool failed=false;
            try{LayerCase(false,new Layer(),new Layer{Type=type});}catch(InvalidDataException){failed=true;}
            Check(failed,"no unmasked or linework-incomplete raster for type "+type);
        }
    }
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc,byte[] info,uint usage,out IntPtr dst,IntPtr section,uint offset);
    static void ColorTest(string title,AlphaMode mode,byte[] data,byte[] expected)
    {
        var header=new byte[44];header[0]=40;header[4]=2;
        Buffer.BlockCopy(BitConverter.GetBytes(-1),0,header,8,4);header[12]=1;header[14]=32;
        var h=CreateDIBSection(IntPtr.Zero,header,0,out var bits,IntPtr.Zero,0);
        if(h==IntPtr.Zero)throw new Exception("DIB allocation failed");
        try{
            Marshal.Copy(data,0,bits,data.Length);
            var result=BitmapInterop.CreateBitmapSourceFromHBitmap(h,mode);
            byte[] raw=new byte[8];result.CopyPixels(raw,8,0);
            Check(raw.SequenceEqual(expected)&&result.IsFrozen,"HBITMAP "+title+" "+result.Format+" "+BitConverter.ToString(raw));
        }finally{NativeMethods.DeleteObject(h);}
    }
    static void Alpha()
    {
        var opaque=new byte[]{0,0,255,255,0,255,0,255};
        var binary=new byte[]{0,0,255,255,0,0,0,0};
        var semi=new byte[]{0,0,255,128,0,0,0,0};
        var premul=new byte[]{0,0,128,128,0,0,0,0};
        var bgrx=new byte[]{0,0,255,0,0,255,0,0};
        ColorTest("opaque",AlphaMode.Straight,opaque,opaque);
        ColorTest("binary",AlphaMode.Straight,binary,binary);
        ColorTest("binary auto",AlphaMode.Auto,binary,binary);
        ColorTest("semi",AlphaMode.Straight,semi,semi);
        ColorTest("premultiplied",AlphaMode.Premultiplied,premul,premul);
        ColorTest("BGRX",AlphaMode.Opaque,bgrx,opaque);
        ColorTest("BGRX-auto",AlphaMode.Auto,bgrx,opaque);
        ColorTest("transparent",AlphaMode.Straight,new byte[8],new byte[8]);
    }
}
