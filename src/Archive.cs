using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace FileLens
{
    // Read the bounded central directory first. Framework ZipArchive alone does
    // not expose the CRC or validate it when reading an entry to completion.
    internal sealed class Archive : IDisposable
    {
        const long MaxCentral = 64L*1024*1024;
        internal struct Info { public uint Crc; public ushort Flags,Method; }
        public readonly List<Info> Headers;
        public readonly ZipArchive Zip;
        readonly FileStream input;
        public Archive(string file)
        {
            input=new FileStream(file, FileMode.Open,FileAccess.Read,FileShare.Read);
            try {
                Headers=ReadHeaders(input);
                input.Position=0;
                Zip=new ZipArchive(input,ZipArchiveMode.Read,true);
                if(Zip.Entries.Count!=Headers.Count) throw new InvalidDataException("ZIP 条目数不一致");
            } catch { Zip?.Dispose(); input.Dispose(); throw; }
        }
        static List<Info> ReadHeaders(FileStream stream)
        {
            int tailSize=(int)Math.Min(stream.Length,65557);
            stream.Seek(-tailSize,SeekOrigin.End);
            using(var reader=new BinaryReader(stream,Encoding.UTF8,true)) {
                var tail=reader.ReadBytes(tailSize);
                int i=tail.Length-22;
                while(i>=0 && !(BitConverter.ToUInt32(tail,i)==0x06054b50 && i+22+BitConverter.ToUInt16(tail,i+20)==tail.Length)) i--;
                if(i<0) throw new InvalidDataException("ZIP 末尾目录损坏或格式不受支持");
                if(BitConverter.ToUInt32(tail,i+4)!=0) throw new InvalidDataException("请先合并分卷压缩包");
                ushort diskEntries=BitConverter.ToUInt16(tail,i+8);
                long count=BitConverter.ToUInt16(tail,i+10);
                if(count!=65535 && diskEntries!=count) throw new InvalidDataException("请先合并分卷压缩包");
                long size=BitConverter.ToUInt32(tail,i+12), offset=BitConverter.ToUInt32(tail,i+16);
                long boundary=stream.Length-tailSize+i;
                if(count==65535 || size==uint.MaxValue || offset==uint.MaxValue) {
                    if(boundary<20) throw new InvalidDataException("ZIP64 目录缺失");
                    stream.Position=boundary-20;
                    if(reader.ReadUInt32()==0x07064b50) {
                        if(reader.ReadUInt32()!=0) throw new InvalidDataException("分卷包未核实");
                        long pos=reader.ReadInt64();
                        uint totalDisks=reader.ReadUInt32();
                        if(totalDisks>1) throw new InvalidDataException("分卷包未核实");
                        if(pos<0 || pos>boundary-56) throw new InvalidDataException("ZIP64 偏移异常");
                        stream.Position=pos;
                        if(reader.ReadUInt32()!=0x06064b50) throw new InvalidDataException("ZIP64 目录异常");
                        stream.Position=pos+16;
                        if(reader.ReadInt64()!=0) throw new InvalidDataException("分卷包未核实");
                        long onDisk=reader.ReadInt64();count=reader.ReadInt64();
                        if(onDisk!=count) throw new InvalidDataException("分卷包未核实");
                        size=reader.ReadInt64();offset=reader.ReadInt64();
                        boundary=pos;
                    } else if(size==uint.MaxValue || offset==uint.MaxValue) throw new InvalidDataException("ZIP64 目录缺失");
                }
                if(count<0 || count>Scanner.MaxFiles || size<0 || size>MaxCentral || offset<0 || offset>boundary-size)
                    throw new InvalidDataException("ZIP 目录过大或结构异常（上限 100,000 项、64 MB 目录）");
                var result=new List<Info>((int)count);
                stream.Position=offset;
                for(int j=0;j<count;j++) {
                    long start=stream.Position;
                    if(start>offset+size-46 || reader.ReadUInt32()!=0x02014b50) throw new InvalidDataException("ZIP 目录条目损坏");
                    stream.Position=start+8;
                    var header=new Info {Flags=reader.ReadUInt16(),Method=reader.ReadUInt16()};
                    stream.Position=start+16; header.Crc=reader.ReadUInt32();
                    stream.Position=start+28;
                    int name=reader.ReadUInt16(), extra=reader.ReadUInt16(), comment=reader.ReadUInt16();
                    var end=start+46+name+extra+comment;
                    if(name>8192 || end>offset+size) throw new InvalidDataException("ZIP 条目长度异常");
                    stream.Position=end;
                    result.Add(header);
                }
                return result;
            }
        }
        public void Dispose() { Zip.Dispose(); input.Dispose(); }
    }
    internal static class Crc
    {
        static readonly uint[] Table=Build();
        static uint[] Build()
        {
            var table=new uint[256];
            for(uint n=0;n<table.Length;n++) {
                uint r=n;
                for(int i=0;i<8;i++) r=(r&1)!=0 ? (r>>1)^0xEDB88320u : (r>>1);
                table[n]=r;
            }
            return table;
        }
        public static uint Update(uint old,byte[] bytes,int n)
        {
            for(int i=0;i<n;i++) old=Table[(old^bytes[i])&255]^(old>>8);
            return old;
        }
    }
}
