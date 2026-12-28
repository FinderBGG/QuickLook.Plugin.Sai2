using System.Threading;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QuickLook.Plugin.Sai2;

internal static partial class Sai1DocumentPreviewLoader
{
    private enum SaiLayerType : ushort
    {
        RootLayer = 0,
        Layer = 3,
        Unknown4 = 4,
        Linework = 5,
        Mask = 6,
        Unknown7 = 7,
        Set = 8
    }

    private struct SaiFatEntry
    {
        public uint Flags;

        public string Name;

        public byte Type;

        public uint PageIndex;

        public uint Size;
    }

    private sealed class SaiLayerInfo
    {
        public uint Identifier { get; set; }

        public SaiLayerType Type { get; set; }

        public uint RawType { get; set; }

        public int BoundsX { get; set; }

        public int BoundsY { get; set; }

        public int BoundsWidth { get; set; }

        public int BoundsHeight { get; set; }

        public byte Opacity { get; set; }

        public bool Visible { get; set; }

        public bool PreserveOpacity { get; set; }

        public bool Clipping { get; set; }

        public string BlendMode { get; set; }

        public string Name { get; set; }

        public uint ParentSetId { get; set; }

        public uint ParentLayerId { get; set; }

        public int RasterOffset { get; set; }

        public byte[] FileBytes { get; set; }
    }

    private sealed class SaiVirtualFileSystem
    {
        private readonly FileStream input;
        private readonly CancellationToken cancel;
        private readonly Dictionary<uint, byte[]> _pageCache = new Dictionary<uint, byte[]>();
        public bool IsOpen => input != null;
        public uint PageCount { get; }

        public SaiVirtualFileSystem(FileStream stream,CancellationToken token)
        {
            if(stream.Length==0 || stream.Length%4096!=0)throw new InvalidDataException("The SAI file is incomplete. Wait for it to finish saving.").WithChinese("SAI 文件尚未写入完整。");
            input=stream;
            cancel=token;
            PageCount=checked((uint)(stream.Length/4096));
        }

        public SaiFatEntry? GetEntry(string path)
        {
            if (!IsOpen || string.IsNullOrWhiteSpace(path))
            {
                return null;
            }
            string[] array = path.Trim('/', '\\').Split(new char[2] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (array.Length == 0)
            {
                return null;
            }
            uint folderPageIndex = 2u;
            for (int i = 0; i < array.Length; i++)
            {
                SaiFatEntry? result = FindEntryInFolder(folderPageIndex, array[i]);
                if (!result.HasValue)
                {
                    return null;
                }
                if (i == array.Length - 1)
                {
                    return result;
                }
                if (result.Value.Type != 16)
                {
                    return null;
                }
                folderPageIndex = result.Value.PageIndex;
            }
            return null;
        }

        public byte[] ReadEntryBytes(SaiFatEntry entry,int limit)
        {
            if (!IsOpen || entry.Size == 0 || entry.PageIndex == 0)
            {
                return null;
            }
            if(entry.Size>input.Length) throw new InvalidDataException("The SAI data is incomplete. Try again after saving.").WithChinese("SAI 数据尚未写入完整。");
            int num=checked((int)Math.Min(entry.Size,(uint)limit));
            byte[] array = new byte[num];
            int num2 = 0;
            uint num3 = entry.PageIndex;
            while (num2 < num && num3 != 0)
            {
                byte[] decryptedPage = GetDecryptedPage(num3);
                int num4 = Math.Min(4096, num - num2);
                Buffer.BlockCopy(decryptedPage, 0, array, num2, num4);
                num2 += num4;
                if (num2 < num)
                {
                    num3 = GetNextPageIndex(num3);
                }
            }
            if (num2 != num)
            {
                return null;
            }
            return array;
        }

        private SaiFatEntry? FindEntryInFolder(uint folderPageIndex, string name)
        {
            uint seen=0;
            for (uint num = folderPageIndex; num != 0; num = GetNextPageIndex(num))
            {
                if(++seen>PageCount)throw new InvalidDataException("Could not read the SAI document index.").WithChinese("SAI 目录读取失败。");
                byte[] decryptedPage = GetDecryptedPage(num);
                bool flag = false;
                for (int i = 0; i < 64; i++)
                {
                    int offset = i * 64;
                    if (ReadUInt32(decryptedPage, offset) == 0)
                    {
                        flag = true;
                        break;
                    }
                    SaiFatEntry value = ParseFatEntry(decryptedPage, offset);
                    if (string.Equals(value.Name, name, StringComparison.Ordinal))
                    {
                        return value;
                    }
                }
                if (flag)
                {
                    break;
                }
            }
            return null;
        }

        private SaiFatEntry ParseFatEntry(byte[] page, int offset)
        {
            return new SaiFatEntry
            {
                Flags = ReadUInt32(page, offset),
                Name = ReadNullTerminatedAscii(page, offset + 4, 32),
                Type = page[offset + 38],
                PageIndex = ReadUInt32(page, offset + 40),
                Size = ReadUInt32(page, offset + 44)
            };
        }

        private uint GetNextPageIndex(uint pageIndex)
        {
            byte[] decryptedPage = GetDecryptedPage(NearestTableIndex(pageIndex));
            int offset = checked((int)unchecked(pageIndex % 512) * 8) + 4;
            return ReadUInt32(decryptedPage, offset);
        }

        private byte[] GetDecryptedPage(uint pageIndex)
        {
            if (!IsOpen || pageIndex >= PageCount)
            {
                throw new InvalidDataException("Invalid SAI page index.").WithChinese("SAI 页面索引无效。");
            }
            cancel.ThrowIfCancellationRequested();
            if (_pageCache.TryGetValue(pageIndex, out var value))
            {
                return value;
            }
            byte[] array = new byte[4096];
            checked
            {
                input.Position=(long)pageIndex*4096;
                int got=0;
                while(got<4096)
                {
                    int read=input.Read(array,got,4096-got);
                    if(read==0)throw new EndOfStreamException();
                    got+=read;
                }
                if (IsTableIndex(pageIndex))
                {
                    DecryptTable(array, pageIndex);
                }
                else
                {
                    uint num = ReadUInt32(GetDecryptedPage(NearestTableIndex(pageIndex)), (int)unchecked(pageIndex % 512) * 8);
                    if (num == 0)
                    {
                        throw new InvalidDataException("Encountered an unallocated SAI page.").WithChinese("SAI 页面未分配。");
                    }
                    DecryptData(array, num);
                    if (ComputeChecksum(array) != num)
                    {
                        throw new InvalidDataException("SAI page checksum mismatch.").WithChinese("SAI 页面校验失败。");
                    }
                }
                if(_pageCache.Count>=256)_pageCache.Clear();
                _pageCache[pageIndex] = array;
                return array;
            }
        }

        private static bool IsTableIndex(uint pageIndex)
        {
            return pageIndex % 512 == 0;
        }
    }

    private const int PageSize = 4096;

    private const int TableSpan = 512;

    private const uint RootPageIndex = 2u;

    private const int FatEntrySize = 64;

    private const int LayerHeaderSize = 37;

    private const int RasterTileSize = 32;

    private const uint FileEntryType = 128u;

    private const uint FolderEntryType = 16u;

    private const uint ThumbnailMagic = 842222914u;

    private static SaiLayerInfo ParseLayerInfo(byte[] layerBytes, SaiLayerType layerType)
    {
        if (layerBytes == null || layerBytes.Length < 37)
        {
            return null;
        }
        SaiLayerInfo saiLayerInfo = new SaiLayerInfo
        {
            Type = layerType,
            RawType = ReadUInt32(layerBytes, 0),
            Identifier = ReadUInt32(layerBytes, 4),
            BoundsX = ReadInt32(layerBytes, 8),
            BoundsY = ReadInt32(layerBytes, 12),
            BoundsWidth = ReadInt32(layerBytes, 16),
            BoundsHeight = ReadInt32(layerBytes, 20),
            Opacity = layerBytes[28],
            Visible = (layerBytes[29] != 0),
            PreserveOpacity = (layerBytes[30] != 0),
            Clipping = (layerBytes[31] != 0),
            BlendMode = ReadTag(layerBytes, 33),
            FileBytes = layerBytes,
            RasterOffset = 37
        };
        int num = 37;
        while (num + 4 <= layerBytes.Length)
        {
            uint num2 = ReadUInt32(layerBytes, num);
            num += 4;
            if (num2 == 0)
            {
                saiLayerInfo.RasterOffset = num;
                return saiLayerInfo;
            }
            if (num + 4 > layerBytes.Length)
            {
                return null;
            }
            int num3 = checked((int)ReadUInt32(layerBytes, num));
            num += 4;
            if (num3 < 0 || num + num3 > layerBytes.Length)
            {
                return null;
            }
            switch (ReadTag(num2))
            {
            case "name":
                saiLayerInfo.Name = ReadNullTerminatedAscii(layerBytes, num, num3);
                break;
            case "pfid":
                if (num3 >= 4)
                {
                    saiLayerInfo.ParentSetId = ReadUInt32(layerBytes, num);
                }
                break;
            case "plid":
                if (num3 >= 4)
                {
                    saiLayerInfo.ParentLayerId = ReadUInt32(layerBytes, num);
                }
                break;
            }
            num += num3;
        }
        return null;
    }

    private static bool CompositeRasterLayer(byte[] canvasPixels, int canvasWidth, int canvasHeight, SaiLayerInfo layer, byte effectiveOpacity,bool clip,CancellationToken cancel)
    {
        if(layer.BoundsWidth==0||layer.BoundsHeight==0)return false;
        if (layer.FileBytes == null || layer.BoundsWidth < 0 || layer.BoundsHeight < 0 || layer.BoundsWidth % 32 != 0 || layer.BoundsHeight % 32 != 0 || layer.RasterOffset < 0 || layer.RasterOffset > layer.FileBytes.Length)
        {
            throw new InvalidDataException("The SAI raster data is invalid.").WithChinese("SAI 栅格数据无效。");
        }
        int num = layer.BoundsWidth / 32;
        int num2 = layer.BoundsHeight / 32;
        int num3 = checked(num * num2);
        if (layer.RasterOffset + num3 > layer.FileBytes.Length)
        {
            throw new InvalidDataException("The SAI raster data is invalid.").WithChinese("SAI 栅格数据无效。");
        }
        int rasterOffset = layer.RasterOffset;
        byte[] array = new byte[num3];
        Buffer.BlockCopy(layer.FileBytes, rasterOffset, array, 0, num3);
        rasterOffset += num3;
        byte[] array2 = new byte[4096];
        bool result = false;
        for (int i = 0; i < num2; i++)
        {
            for (int j = 0; j < num; j++)
            {
                if ((j&63)==0) cancel.ThrowIfCancellationRequested();
                if (array[i * num + j] == 0)
                {
                    continue;
                }
                Array.Clear(array2, 0, array2.Length);
                for (int k = 0; k < 8; k++)
                {
                    if (rasterOffset + 2 > layer.FileBytes.Length)
                    {
                        throw new InvalidDataException("The SAI raster data is incomplete.").WithChinese("SAI 栅格数据不完整。");
                    }
                    int num4 = ReadUInt16(layer.FileBytes, rasterOffset);
                    rasterOffset += 2;
                    if (num4 < 0 || rasterOffset + num4 > layer.FileBytes.Length)
                    {
                        throw new InvalidDataException("The SAI raster data is incomplete.").WithChinese("SAI 栅格数据不完整。");
                    }
                    if (k < 4 && num4 > 0)
                    {
                        DecompressRleStride(array2, k, layer.FileBytes, rasterOffset, num4, 4, 1024);
                    }
                    rasterOffset += num4;
                }
                if (CompositeTile(canvasPixels, canvasWidth, canvasHeight, layer, j, i, array2, effectiveOpacity,clip))
                {
                    result = true;
                }
            }
        }
        return result;
    }

    private static bool CompositeTile(byte[] canvasPixels, int canvasWidth, int canvasHeight, SaiLayerInfo layer, int tileX, int tileY, byte[] tilePixels, byte layerOpacity,bool clip)
    {
        bool result = false;
        int num = layer.BoundsX + tileX * 32;
        int num2 = layer.BoundsY + tileY * 32;
        for (int i = 0; i < 32; i++)
        {
            int num3 = num2 + i;
            if (num3 < 0 || num3 >= canvasHeight)
            {
                continue;
            }
            for (int j = 0; j < 32; j++)
            {
                int num4 = num + j;
                if (num4 < 0 || num4 >= canvasWidth)
                {
                    continue;
                }
                int num5 = (i * 32 + j) * 4;
                byte b = tilePixels[num5];
                byte b2 = tilePixels[num5 + 1];
                byte b3 = tilePixels[num5 + 2];
                byte b4 = tilePixels[num5 + 3];
                if (b4 != 0)
                {
                    if (layerOpacity != 100)
                    {
                        b = (byte)ScaleByte(b, layerOpacity);
                        b2 = (byte)ScaleByte(b2, layerOpacity);
                        b3 = (byte)ScaleByte(b3, layerOpacity);
                        b4 = (byte)ScaleByte(b4, layerOpacity);
                    }
                    if (b4 != 0)
                    {
                        int destinationIndex = (num3 * canvasWidth + num4) * 4;
                        if(clip)
                        {
                            int a=canvasPixels[destinationIndex+3], inv=255-b4;
                            canvasPixels[destinationIndex]=(byte)Math.Min(255,(a*b+canvasPixels[destinationIndex]*inv+127)/255);
                            canvasPixels[destinationIndex+1]=(byte)Math.Min(255,(a*b2+canvasPixels[destinationIndex+1]*inv+127)/255);
                            canvasPixels[destinationIndex+2]=(byte)Math.Min(255,(a*b3+canvasPixels[destinationIndex+2]*inv+127)/255);
                        }
                        else CompositePremultipliedSourceOver(canvasPixels, destinationIndex, b, b2, b3, b4);
                        result = true;
                    }
                }
            }
        }
        return result;
    }

    private static bool IsSupportedBlendMode(string blendMode)
    {
        if (!string.Equals(blendMode, "norm", StringComparison.Ordinal) && !string.Equals(blendMode, "pass", StringComparison.Ordinal))
        {
            return string.IsNullOrEmpty(blendMode);
        }
        return true;
    }

    private static void CompositePremultipliedSourceOver(byte[] destination, int destinationIndex, byte sourceBlue, byte sourceGreen, byte sourceRed, byte sourceAlpha)
    {
        int num = 255 - sourceAlpha;
        destination[destinationIndex] = (byte)Math.Min(255, sourceBlue + (destination[destinationIndex] * num + 127) / 255);
        destination[destinationIndex + 1] = (byte)Math.Min(255, sourceGreen + (destination[destinationIndex + 1] * num + 127) / 255);
        destination[destinationIndex + 2] = (byte)Math.Min(255, sourceRed + (destination[destinationIndex + 2] * num + 127) / 255);
        destination[destinationIndex + 3] = (byte)Math.Min(255, sourceAlpha + (destination[destinationIndex + 3] * num + 127) / 255);
    }

    private static void DecompressRleStride(byte[] destination, int channel, byte[] source, int sourceOffset, int sourceLength, int stride, int pixelCount)
    {
        int num = sourceOffset;
        int num2 = sourceOffset + sourceLength;
        int num3 = channel;
        int num4 = 0;
        while (num4 < pixelCount && num < num2)
        {
            int num5 = source[num++];
            if (num5 == 128)
            {
                continue;
            }
            if (num5 < 128)
            {
                int num6 = num5 + 1;
                num4 += num6;
                for (int i = 0; i < num6; i++)
                {
                    if (num >= num2)
                    {
                        break;
                    }
                    destination[num3] = source[num++];
                    num3 += stride;
                }
            }
            else
            {
                int num7 = (num5 ^ 0xFF) + 2;
                byte b = source[num++];
                num4 += num7;
                for (int j = 0; j < num7; j++)
                {
                    destination[num3] = b;
                    num3 += stride;
                }
            }
        }
    }

    private static int ScaleByte(int value, int opacity)
    {
        return (value * opacity + 50) / 100;
    }

    private static uint ReadUInt32(byte[] data, int offset)
    {
        return BitConverter.ToUInt32(data, offset);
    }

    private static int ReadInt32(byte[] data, int offset)
    {
        return BitConverter.ToInt32(data, offset);
    }

    private static ushort ReadUInt16(byte[] data, int offset)
    {
        return BitConverter.ToUInt16(data, offset);
    }

    private static string ReadTag(byte[] data, int offset)
    {
        return new string(new char[4]
        {
            (char)data[offset + 3],
            (char)data[offset + 2],
            (char)data[offset + 1],
            (char)data[offset]
        });
    }

    private static string ReadTag(uint tagValue)
    {
        byte[] bytes = BitConverter.GetBytes(tagValue);
        return new string(new char[4]
        {
            (char)bytes[3],
            (char)bytes[2],
            (char)bytes[1],
            (char)bytes[0]
        });
    }

    private static string ReadNullTerminatedAscii(byte[] data, int offset, int maxLength)
    {
        int i = offset;
        for (int num = offset + maxLength; i < num && i < data.Length && data[i] != 0; i++)
        {
        }
        return Encoding.ASCII.GetString(data, offset, i - offset);
    }

    private static void DecryptTable(byte[] page, uint pageIndex)
    {
        uint num = NearestTableIndex(pageIndex);
        for (int i = 0; i < 1024; i++)
        {
            int offset = i * 4;
            uint num2 = ReadUInt32(page, offset);
            uint value = num ^ num2 ^ KeySum(num);
            num = num2;
            WriteUInt32(page, offset, RotateLeft(value, 16));
        }
    }

    private static void DecryptData(byte[] page, uint pageChecksum)
    {
        uint num = pageChecksum;
        for (int i = 0; i < 1024; i++)
        {
            int offset = i * 4;
            uint num2 = ReadUInt32(page, offset);
            uint value = num2 - (num ^ KeySum(num));
            num = num2;
            WriteUInt32(page, offset, value);
        }
    }

    private static uint ComputeChecksum(byte[] page)
    {
        uint num = 0u;
        for (int i = 0; i < 1024; i++)
        {
            num = RotateLeft(num, 1);
            num ^= ReadUInt32(page, i * 4);
        }
        return num | 1;
    }

    private static uint KeySum(uint value)
    {
        uint[] values = Sai1UserKey.Values;
        return values[value & 0xFF] + values[(value >> 8) & 0xFF] + values[(value >> 16) & 0xFF] + values[(value >> 24) & 0xFF];
    }

    private static void WriteUInt32(byte[] data, int offset, uint value)
    {
        Buffer.BlockCopy(BitConverter.GetBytes(value), 0, data, offset, 4);
    }

    private static uint RotateLeft(uint value, int count)
    {
        return (value << count) | (value >> 32 - count);
    }

    private static uint NearestTableIndex(uint pageIndex)
    {
        return pageIndex / 512 * 512;
    }
}
