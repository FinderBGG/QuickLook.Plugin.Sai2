using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace QuickLook.Plugin.Sai2;

internal static class PngExport
{
    internal static void Save(Preview frame,string target,string original,CancellationToken token)
    {
        if(!string.Equals(Path.GetExtension(target),".png",StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFullPath(target),Path.GetFullPath(original),StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a different PNG filename to keep the original canvas intact.").WithChinese("请另选 PNG 文件名，不能覆盖画布。");
        Atomic(target,stream=>{
            if(frame.Document!=null&&frame.Scaled) WriteLarge(frame.Document,stream,token);
            else
            {
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frame.Image));
                encoder.Save(stream);
            }
        },token);
    }
    internal static void Atomic(string path,Action<Stream> write,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string full=Path.GetFullPath(path);
        string temporary=Path.Combine(Path.GetDirectoryName(full),".ql-sai-"+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        bool exists=File.Exists(full);
        try
        {
            using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536))
            {
                created=true;
                write(file);
                if(file.Length==0)throw new IOException("The encoder did not write any image data.").WithChinese("编码器没有写入图像。");
                file.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            if(exists)File.Replace(temporary,full,null);
            else File.Move(temporary,full);
            created=false;
        }
        finally{if(created&&File.Exists(temporary))File.Delete(temporary);}
    }

    // PNG scanlines are generated from a single reusable tile band at native resolution.
    private static void WriteLarge(Sai2Document doc,Stream stream,CancellationToken cancel)
    {
        int w=doc.Width,h=doc.Height;
        var signature=new byte[]{137,80,78,71,13,10,26,10};
        stream.Write(signature,0,8);
        var header=new byte[13];
        Big(header,0,(uint)w); Big(header,4,(uint)h); header[8]=8;header[9]=6;
        Chunk(stream,"IHDR",header,13);
        byte[] density={0,0,14,196,0,0,14,196,1};
        Chunk(stream,"pHYs",density,9);
        using var idat=new Idat(stream);
        idat.WriteByte(0x78);idat.WriteByte(0x01);
        uint a=1,b=0;
        using(var deflate=new DeflateStream(idat,CompressionLevel.Fastest,true))
        {
            var band=new uint[checked(w*Math.Min(h,256))];
            var workspace=new Sai2Document.Tile[6];
            var row=new byte[checked(w*4+1)];
            row[0]=1; // Sub filter
            for(int y=0;y<h;y+=256)
            {
                int rows=Math.Min(h-y,256);
                doc.ReadPixels(new Int32Rect(0,y,w,rows),1,cancel,band,workspace);
                for(int i=0;i<rows;i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    uint prev=0;
                    for(int x=0,t=1;x<w;x++,t+=4)
                    {
                        uint v=band[i*w+x];
                        row[t]=unchecked((byte)((v>>16)-(prev>>16)));
                        row[t+1]=unchecked((byte)((v>>8)-(prev>>8)));
                        row[t+2]=unchecked((byte)(v-prev));
                        row[t+3]=unchecked((byte)((v>>24)-(prev>>24)));
                        prev=v;
                    }
                    for(int p=0;p<row.Length;)
                    {
                        int last=Math.Min(p+5552,row.Length);
                        while(p<last) { a+=row[p++]; b+=a; }
                        a%=65521; b%=65521;
                    }
                    deflate.Write(row,0,row.Length);
                }
            }
        }
        byte[] sum=new byte[4];Big(sum,0,b<<16|a);
        idat.Write(sum,0,4);idat.Flush();
        Chunk(stream,"IEND",Array.Empty<byte>(),0);
        doc.Revision.Check(doc.Path);
    }
    private static void Big(byte[] p,int i,uint n)
    {
        p[i]=(byte)(n>>24);p[i+1]=(byte)(n>>16);p[i+2]=(byte)(n>>8);p[i+3]=(byte)n;
    }
    private static readonly uint[] Table=CreateCrcTable();
    private static uint[] CreateCrcTable()
    {
        var lut=new uint[256];
        for(uint i=0;i<256;i++)
        {
            uint c=i;
            for(int bit=0;bit<8;bit++)c=(c&1)==1?(c>>1)^0xedb88320u:c>>1;
            lut[i]=c;
        }
        return lut;
    }
    private static void Chunk(Stream output,string kind,byte[] buffer,int count)
    {
        var h=new byte[8];Big(h,0,(uint)count);
        Encoding.ASCII.GetBytes(kind,0,4,h,4);
        uint crc=uint.MaxValue;
        for(int i=4;i<8;i++)crc=(crc>>8)^Table[(byte)(crc^h[i])];
        for(int i=0;i<count;i++)crc=(crc>>8)^Table[(byte)(crc^buffer[i])];
        output.Write(h,0,8);output.Write(buffer,0,count);
        Big(h,0,~crc);output.Write(h,0,4);
    }
    private sealed class Idat:Stream
    {
        private readonly Stream output;
        private readonly byte[] data=new byte[131072];
        private int filled;
        public Idat(Stream stream){output=stream;}
        public override void Flush(){if(filled!=0){Chunk(output,"IDAT",data,filled);filled=0;}}
        public override void Write(byte[] buffer,int offset,int count)
        {
            while(count>0)
            {
                int n=Math.Min(count,data.Length-filled);
                Buffer.BlockCopy(buffer,offset,data,filled,n);
                offset+=n;filled+=n;count-=n;
                if(filled==data.Length)Flush();
            }
        }
        public override bool CanRead=>false;
        public override bool CanSeek=>false;
        public override bool CanWrite=>true;
        public override int Read(byte[] b,int n,int l)=>throw new NotSupportedException();
        public override long Seek(long n,SeekOrigin o)=>throw new NotSupportedException();
        public override void SetLength(long n)=>throw new NotSupportedException();
        public override long Position {get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override long Length=>throw new NotSupportedException();
    }
}
