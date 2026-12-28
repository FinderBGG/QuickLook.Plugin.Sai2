using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickLook.Plugin.Sai2;

internal static partial class Sai1DocumentPreviewLoader
{
    internal static Preview Read(string path, CancellationToken cancel, Action<Preview> first)
    {
        using var input=Sai2Document.Open(path);
        var fs=new SaiVirtualFileSystem(input,cancel);
        byte[] ReadEntry(string name,int limit)
        {
            var entry=fs.GetEntry(name);
            return entry.HasValue ? fs.ReadEntryBytes(entry.Value,limit) : null;
        }
        return Compose(ReadEntry,cancel,first);
    }

    // Both the document reader and the regression fixtures enter here.
    internal static Preview Compose(Func<string,int,byte[]> read,CancellationToken cancel,Action<Preview> first)
    {
        var canvas=read("canvas",12);
        var table=read("laytbl",8*1024*1024);
        if(canvas==null||canvas.Length<12||table==null||table.Length<4)
            throw new InvalidDataException("Could not read the SAI canvas or layer index.").WithChinese("无法读取 SAI 画布或图层索引。");
        int width=ReadInt32(canvas,4), height=ReadInt32(canvas,8);
        int count=ReadInt32(table,0);
        if(width<1||height<1||count<0||count>(table.Length-4)/8)
            throw new InvalidDataException("The SAI canvas or layer index is incomplete.").WithChinese("SAI 画布或图层索引不完整。");
        var layers=new List<SaiLayerInfo>();
        var groups=new Dictionary<uint,SaiLayerInfo>();
        for(int n=0;n<count;n++)
        {
            cancel.ThrowIfCancellationRequested();
            var id=ReadUInt32(table,4+n*8);
            var kind=(SaiLayerType)ReadUInt16(table,8+n*8);
            if(kind==SaiLayerType.RootLayer)continue;
            string key=$"/layers/{id:x8}";
            var header=read(key,4096);
            var layer=ParseLayerInfo(header,kind);
            if(layer==null&&header?.Length==4096)layer=ParseLayerInfo(read(key,4194304),kind);
            if(layer==null)throw new InvalidDataException("The layer information is unreadable. Layer visibility cannot be verified.").WithChinese("SAI 图层信息读取失败，无法确定图层可见性。");
            layer.FileBytes=null;
            layer.Identifier=id;
            layers.Add(layer);
            if(kind==SaiLayerType.Set)groups[id]=layer;
        }
        var visible=new Dictionary<SaiLayerInfo,byte>();
        var features=new SortedDictionary<string,Caption>(StringComparer.Ordinal);
        void Mark(string english,string chinese) => features[english]=new Caption(english,chinese);
        bool paint=false,opaqueBaseRequired=false;
        foreach(var layer in layers)
        {
            byte opacity=Visibility(layer,groups);
            visible[layer]=opacity;
            if(opacity==0)continue;
            if(layer.Type==SaiLayerType.Layer)paint=true;
            if(layer.Type==SaiLayerType.Linework){paint=true;Mark("linework","线稿");opaqueBaseRequired=true;}
            if(layer.Type==SaiLayerType.Mask){Mark("masks","蒙版");opaqueBaseRequired=true;}
            if(layer.Type!=SaiLayerType.Layer&&layer.Type!=SaiLayerType.Set&&
                layer.Type!=SaiLayerType.Mask&&layer.Type!=SaiLayerType.Linework)
                {Mark("special layers","特殊图层");opaqueBaseRequired=true;paint=true;}
            if(layer.Clipping)Mark("clipping","剪贴");
            if(!IsSupportedBlendMode(layer.BlendMode))Mark("blend modes","特殊混合");
            if(layer.Type==SaiLayerType.Set&&layer.Opacity<100)Mark("group opacity","图层组不透明度");
        }
        long total=(long)width*height;
        bool limited=total>134217728;
        if(paint && (features.Count!=0 || total>5000000))
        {
            var thumb=Thumbnail(read("thumbnail",64*1024*1024));
            if(thumb!=null)
            {
                var feature=features.Count>0 ? Caption.Features(features.Values) : new Caption("large canvas","大画布");
                var preview=new Preview(thumb,width,height,new Caption("SAI embedded thumbnail","SAI 内嵌合成缩略图"),
                    new Caption("Preview resolution only · "+feature.English,feature.Chinese+" · 仅预览分辨率"));
                if(features.Count>0||limited)return preview;
                first?.Invoke(preview);
            }
        }
        if(paint&&opaqueBaseRequired)
        {
            var feature=Caption.Features(features.Values);
            throw new InvalidDataException("This SAI file uses "+feature.English+" and has no usable composite thumbnail.")
                .WithChinese("此 SAI 包含"+feature.Chinese+"，缺少可用的合成缩略图。");
        }
        if(limited)
        {
            if(!paint)return new Preview(White(),width,height,new Caption("No visible SAI layers","SAI 无可见图层"),new Caption("Blank canvas · Preview resolution only","空白画布 · 仅预览分辨率"));
            throw new InvalidDataException("This SAI canvas is too large to composite in memory.").WithChinese("SAI 画布超出整图合成预算。");
        }
        byte[] destination=new byte[checked((int)total*4)];
        // Isolate a clipping chain before placing the result on the canvas.
        byte[] group=null;
        for(int i=0;i<layers.Count;)
        {
            cancel.ThrowIfCancellationRequested();
            var basis=layers[i++];
            if(basis.Type!=SaiLayerType.Layer || basis.Clipping)continue;
            int start=i;
            while(i<layers.Count && layers[i].Type==SaiLayerType.Layer && layers[i].Clipping &&
                  layers[i].ParentSetId==basis.ParentSetId)i++;
            if(visible[basis]==0) continue;
            if(start==i){Draw(basis,destination,false);continue;}
            if(group==null)group=new byte[destination.Length];else Array.Clear(group,0,group.Length);
            Draw(basis,group,false);
            for(int j=start;j<i;j++) if(visible[layers[j]]>0)Draw(layers[j],group,true);
            for(int at=0;at<group.Length;at+=4) {
                if((at&0xfffff)==0)cancel.ThrowIfCancellationRequested();
                if(group[at+3]!=0)CompositePremultipliedSourceOver(destination,at,group[at],group[at+1],group[at+2],group[at+3]);
            }
        }
        void Draw(SaiLayerInfo layer,byte[] dst,bool clip)
        {
            layer.FileBytes=read($"/layers/{layer.Identifier:x8}",int.MaxValue);
            try{CompositeRasterLayer(dst,width,height,layer,visible[layer],clip,cancel);}
            finally{layer.FileBytes=null;}
        }
        for(int at=0;at<destination.Length;at+=4)
        {
            if((at&0xfffff)==0)cancel.ThrowIfCancellationRequested();
            int white=255-destination[at+3];
            for(int j=0;j<3;j++)destination[at+j]=(byte)Math.Min(255,destination[at+j]+white);
            destination[at+3]=255;
        }
        var source=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,destination,width*4);
        source.Freeze();
        return new Preview(source,width,height,paint?new Caption("Visible SAI layers","SAI 可见图层合成"):new Caption("No visible SAI layers","SAI 无可见图层"),
            features.Count>0&&paint ? new Caption("Approximate preview · ","近似合成 · ")+Caption.Features(features.Values):null);
    }
    static BitmapSource White()
    {
        var b=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{255,255,255,255},4);b.Freeze();return b;
    }
    static byte Visibility(SaiLayerInfo layer,Dictionary<uint,SaiLayerInfo> groups)
    {
        if(!layer.Visible||layer.Opacity==0)return 0;
        int opacity=Math.Min(100,(int)layer.Opacity);
        uint id=layer.ParentSetId;int depth=0;
        while(id!=0)
        {
            if(++depth>groups.Count || !groups.TryGetValue(id,out var group))
                throw new InvalidDataException("Could not determine whether the parent layer group is visible.").WithChinese("无法确定 SAI 父组的可见性。");
            if(!group.Visible||group.Opacity==0)return 0;
            opacity=ScaleByte(opacity,Math.Min(100,(int)group.Opacity));
            id=group.ParentSetId;
        }
        return (byte)opacity;
    }
    static BitmapSource Thumbnail(byte[] bytes)
    {
        if(bytes==null||bytes.Length<12||ReadUInt32(bytes,8)!=ThumbnailMagic)return null;
        int w=ReadInt32(bytes,0),h=ReadInt32(bytes,4);
        if(w<1||h<1||(long)w*h>(bytes.Length-12)/4)return null;
        var p=new byte[w*h*4];Buffer.BlockCopy(bytes,12,p,0,p.Length);
        var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,p,w*4);
        image.Freeze();return image;
    }
}
