using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.CompilerServices;

namespace QuickLook.Plugin.Sai2;

// Coordinates are always in original canvas pixels. Tile indexes never retain image data.
internal sealed class Sai2Document
{
    internal readonly int Width, Height;
    internal readonly bool HasThumbnail;
    internal readonly string Path;
    internal readonly Stamp Revision;
    private readonly int columns, channels;
    private readonly long[] offsets;
    private readonly int[] sizes;
    private static readonly byte[] Prefix = CreatePrefix();
    private static byte[] CreatePrefix()
    {
        var lut = new byte[256];
        for (int x=1; x<256; ++x) { int v=x; while ((v&1)==0) { lut[x]++; v>>=1; } }
        return lut;
    }
    internal static FileStream Open(string path) => new FileStream(path,FileMode.Open,FileAccess.Read,
        FileShare.ReadWrite|FileShare.Delete,16384,FileOptions.SequentialScan);
    internal static Size ReadSize(BinaryReader r)
    {
        if (r.BaseStream.Length<64 || System.Text.Encoding.ASCII.GetString(r.ReadBytes(16))!="SAI-CANVAS-TYPE0")
            throw new InvalidDataException("Unrecognized SAI2 canvas header.").WithChinese("无法识别 SAI2 画布头。");
        r.BaseStream.Position=20;
        int w=r.ReadInt32(), h=r.ReadInt32();
        if (w<1 || h<1 || w>1000000 || h>1000000) throw new InvalidDataException("The canvas dimensions are invalid.").WithChinese("画布尺寸无效。");
        return new Size(w,h);
    }
    internal Sai2Document(string path,CancellationToken token)
    {
        Path=path;
        Revision=new Stamp(path);
        using var stream=Open(path);
        using var r=new BinaryReader(stream);
        Size size=ReadSize(r);
        Width=(int)size.Width; Height=(int)size.Height;
        stream.Position=17;
        channels=(r.ReadByte()&7)==0 ? 4 : 3;
        stream.Position=32;
        int count=r.ReadInt32();
        if (count<1 || count>1000000 || stream.Length < 64L+16L*count) throw new InvalidDataException("The canvas index is incomplete.").WithChinese("画布索引不完整。");
        stream.Position=64;
        long start=-1, end=stream.Length;
        var locations=new long[count];
        for (int i=0; i<count; ++i)
        {
            if ((i&255)==0) token.ThrowIfCancellationRequested();
            uint type=r.ReadUInt32(); r.ReadUInt32(); long pos=r.ReadInt64();
            locations[i]=pos;
            if (type==0x6d756874 && pos>=64 && pos<stream.Length) HasThumbnail=true; // thum
            if (type==0x67746e69 && start<0) start=pos; // intg
        }
        if (start<64+16L*count || start>=end) throw new InvalidDataException("This canvas has no embedded composite image.").WithChinese("画布未保存内嵌合成图。");
        foreach (long offset in locations) if (offset>start && offset<end) end=offset;
        stream.Position=start;
        if (r.ReadUInt32()!=0x6d637064) throw new InvalidDataException("This embedded preview format is not supported yet.").WithChinese("内嵌预览编码暂不支持。");
        columns=(Width+255)/256;
        int rows=(Height+255)/256, n=checked(columns*rows);
        long cursor=stream.Position+4L*n;
        if (n>1048576 || cursor>end) throw new InvalidDataException("The composite image tile index is incomplete.").WithChinese("合成图分块表不完整。");
        sizes=new int[n]; offsets=new long[n];
        for (int i=0;i<n;i++)
        {
            if ((i&255)==0) token.ThrowIfCancellationRequested();
            int len=r.ReadInt32();
            if (len<2 || len>2*1024*1024 || cursor+len>end) throw new InvalidDataException("The composite image data is incomplete.").WithChinese("合成图数据不完整。");
            offsets[i]=cursor; sizes[i]=len;
            cursor+=len;
            if (i%columns==columns-1) cursor+=2;
        }
        if (cursor>end) throw new InvalidDataException("The last row of the composite image is incomplete.").WithChinese("合成图末行不完整。");
    }
    internal int FitStep()
    {
        int step=1;
        while (step<256 && ((long)Ceil(Width,step)*Ceil(Height,step)>5000000 ||
            Ceil(Math.Max(Width,Height),step)>4096)) step*=2;
        return step;
    }
    internal static int Ceil(int n,int step) => (n+step-1)/step;
    internal Int32Rect Whole => new Int32Rect(0,0,Width,Height);
    // region starts on a 256-pixel tile boundary, the final row/column can be partial.
    internal BitmapSource Decode(Int32Rect region,int step,CancellationToken token)
    {
        var pixels=ReadPixels(region,step,token);
        int w=Ceil(region.Width,step), h=Ceil(region.Height,step);
        BitmapSource image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,checked(w*4));
        image.Freeze();
        return image;
    }
    internal uint[] ReadPixels(Int32Rect region,int step,CancellationToken token,uint[] reuse=null,Tile[] workspace=null)
    {
        token.ThrowIfCancellationRequested();
        if (step<1||step>256||(step&(step-1))!=0 || ((region.X|region.Y)&255)!=0 ||
            region.X<0 || region.Y<0 || region.Width<1 || region.Height<1 ||
            region.Width>Width-region.X || region.Height>Height-region.Y)
            throw new ArgumentOutOfRangeException(nameof(region));
        int w=Ceil(region.Width,step), h=Ceil(region.Height,step);
        if ((long)w*h>134217728) throw new InvalidOperationException("This image is too large for a single bitmap. Try saving as PNG.").WithChinese("图像超过单次整图操作的内存预算，请在 SAI 中导出。");
        Revision.Check(Path);
        using var file=Open(Path);
        var pixels=reuse??new uint[checked(w*h)];
        int nx=Ceil(region.Width,256), ny=Ceil(region.Height,256);
        int next=0, threads=Math.Min(nx*ny,Math.Max(1,Math.Min(6,Environment.ProcessorCount-1)));
        var options=new ParallelOptions { MaxDegreeOfParallelism=threads, CancellationToken=token };
        // The stream belongs to this request. Workers only serialize compressed reads.
        Parallel.For(0,threads,options, worker=>{
            var tile=workspace==null ? new Tile() : (workspace[worker]??=new Tile());
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int idx, x, y;
                lock (file)
                {
                    int job=next++;
                    if (job>=nx*ny) return;
                    x=job%nx; y=job/nx;
                    idx=(region.Y/256+y)*columns+region.X/256+x;
                    int bytes=sizes[idx];
                    if (tile.Data.Length<bytes+8) tile.Data=new byte[bytes+8];
                    if (file.Position!=offsets[idx]) file.Position=offsets[idx];
                    int got=0;
                    while (got<bytes)
                    {
                        int read=file.Read(tile.Data,got,bytes-got);
                        if (read==0) throw new EndOfStreamException("The canvas changed while a tile was being read. Reopen the preview.").WithChinese("读取图块时画布发生变化。");
                        got+=read;
                    }
                    if (tile.Data[1]!=(byte)(idx%columns)) throw new InvalidDataException("The image tile column is incorrect.").WithChinese("图块列号不一致。");
                    if (idx%columns==columns-1 && (file.ReadByte()<0 || file.ReadByte()!=(byte)columns))
                        throw new InvalidDataException("The end marker for a row of image tiles is incorrect.").WithChinese("图块行结束标记不一致。");
                }
                int tw=Math.Min(256,Width-region.X-x*256), th=Math.Min(256,Height-region.Y-y*256);
                tile.Unpack(sizes[idx],tw,th,channels,token);
                tile.Copy(pixels,w,x*256/step,y*256/step,tw,
                    Math.Min(region.Width-x*256,tw),Math.Min(region.Height-y*256,th),step,channels==4);
            }
        });
        token.ThrowIfCancellationRequested();
        Revision.Check(Path);
        return pixels;
    }
    internal sealed class Tile
    {
        internal byte[] Data=new byte[65544];
        private readonly uint[] image=new uint[65536];
        private readonly short[] delta=new short[1024];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int Predict(int left, int top, int corner, int diff)
        {
            int n=(ushort)(left+top)-corner;
            if ((uint)n>255u) n=n<0?0:255;
            return (ushort)(n+diff);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint ByteValue(int n) => (uint)(n>255 ? 255 : n);

        internal void Unpack(int length,int width,int height,int planes,CancellationToken token)
        {
            // A final short code can fit in the existing bits. Pad the speculative
            // word read, then check the actual byte count consumed at each row.
            Array.Clear(Data,length,8);
            int p=2;
            for (int row=0;row<height;row++)
            {
                if ((row&31)==0) token.ThrowIfCancellationRequested();
                int end=width*4;
                ulong bits=0; int left=0;
                for (int plane=0;plane<planes;plane++)
                {
                    for (int i=plane; i<end;)
                    {
                        if (left<24)
                        {
                            if (p>length+3) throw new InvalidDataException("An image tile is missing pixels.").WithChinese("图块像素不完整。");
                            uint v=(uint)(Data[p]|(Data[p+1]<<8)|(Data[p+2]<<16)|(Data[p+3]<<24));
                            bits|=(ulong)v<<left; left+=32; p+=4;
                        }
                        int z=Prefix[(byte)bits];
                        if ((byte)bits==0) throw new InvalidDataException("Invalid encoding in an image tile.").WithChinese("图块行编码无效。");
                        int code=(z<<1)|(int)((bits>>(z+1))&1);
                        bits>>=z+2; left-=z+2;
                        if (code==0) {delta[i]=0; i+=4;continue;}
                        if (code==15)
                        {
                            int run=(int)(bits&127)+8;
                            bits>>=7;left-=7;
                            if (run>(end+3-i)/4) throw new InvalidDataException("The row length in an image tile is incorrect.").WithChinese("图块行长度不符。");
                            for(int k=0;k<run;k++,i+=4) delta[i]=0;
                            continue;
                        }
                        int unit=1<<code;
                        int amount=unit-1+((int)bits&(unit-1));
                        delta[i]=(short)(((int)bits&unit)==0 ? amount : -amount);
                        i+=4;bits>>=code+1;left-=code+1;
                    }
                }
                p-=left>>3;
                if (p>length) throw new InvalidDataException("A row exceeds the available image tile data.").WithChinese("图块行超出有效长度。");
                int b=0,g=0,r=0,a=0;
                uint corner=0;
                for(int x=0,at=row*width;x<end;x+=4,at++)
                {
                    uint top=row==0 ? 0 : image[at-width];
                    b=Predict(b,(byte)top,(byte)corner,delta[x]);
                    g=Predict(g,(byte)(top>>8),(byte)(corner>>8),delta[x+1]);
                    r=Predict(r,(byte)(top>>16),(byte)(corner>>16),delta[x+2]);
                    uint alpha=0xff000000;
                    if (planes==4)
                    {
                        a=Predict(a,(byte)(top>>24),(byte)(corner>>24),delta[x+3]);
                        alpha=ByteValue(a)<<24;
                    }
                    image[at]=ByteValue(b)|(ByteValue(g)<<8)|(ByteValue(r)<<16)|alpha;
                    corner=top;
                }
            }
            if(p!=length) throw new InvalidDataException("The composite image tile length is incorrect.").WithChinese("合成图块长度不符。");
        }
        internal void Copy(uint[] dst,int stride,int dx,int dy,int srcStride,int w,int h,int step,bool alpha)
        {
            for (int y=0; y<h; y+=step)
            {
                int to=(dy+y/step)*stride+dx;
                if (step==1) {Array.Copy(image,y*srcStride,dst,to,w);continue;}
                int bottom=Math.Min(y+step,h);
                for (int x=0;x<w;x+=step)
                {
                    int right=Math.Min(x+step,w), count=(right-x)*(bottom-y);
                    long b=0,g=0,r=0,a=0;
                    for (int iy=y;iy<bottom;iy++)
                    {
                        int offset=iy*srcStride;
                        for (int ix=x;ix<right;ix++)
                        {
                            uint v=image[offset+ix];
                            uint weight=alpha ? v>>24 : 1u;
                            b+=(byte)v*weight;
                            g+=(byte)(v>>8)*weight;
                            r+=(byte)(v>>16)*weight;
                            a+=weight;
                        }
                    }
                    if (a==0) dst[to++]=0;
                    else {
                        long half=a>>1;
                        long opacity=alpha ? (a+count/2)/count : 255;
                        dst[to++]=(uint)(((b+half)/a)|(((g+half)/a)<<8)|(((r+half)/a)<<16)|(opacity<<24));
                    }
                }
            }
        }
    }
}
