using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace FileLens
{
    internal sealed class Scanner
    {
        internal const int MaxFiles = 100000;
        const long ZipBudget = 32L*1024*1024*1024;
        const long ZipItemLimit = 8L*1024*1024*1024;
        static readonly Regex Device = new Regex(@"^(con|prn|aux|nul|conin\$|conout\$|com[0-9¹²³]|lpt[0-9¹²³]) *(?:\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly char[] Invalid = Path.GetInvalidFileNameChars();
        static readonly UTF8Encoding StrictUtf8=new UTF8Encoding(false,true);
        readonly byte[] buffer=new byte[131072];
        readonly CancellationToken cancel;
        readonly IProgress<string> progress;
        readonly Stopwatch clock=Stopwatch.StartNew();
        int numFiles;
        long numBytes;
        public Scanner(CancellationToken token=default,IProgress<string> status=null) { cancel=token;progress=status; }
        internal static bool Safe(string relative)
        {
            return !string.IsNullOrWhiteSpace(relative) && relative.Length<=4096 &&
                !relative.Contains('\uFFFD') && relative.Split('\\').All(p=>
                    p.Length>0 && p.Length<=255 && p.IndexOfAny(Invalid)<0 && !p.EndsWith(".") && !p.EndsWith(" ") && !Device.IsMatch(p));
        }
        internal static void LocalOnly(string path)
        {
            if(path.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network)
                throw new IOException("只支持本地磁盘");
            for(var p=path;p!=null;p=Path.GetDirectoryName(p)) {
                CheckAttributes(File.GetAttributes(p));
            }
        }
        static void CheckAttributes(FileAttributes attr)
        {
            if((attr & (FileAttributes.ReparsePoint|FileAttributes.Offline|(FileAttributes)0x40000|(FileAttributes)0x400000))!=0)
                throw new IOException("已跳过链接、重解析点或离线文件");
        }
        public Report Inspect(string[] paths)
        {
            var sources=new List<Source>();
            foreach(var path in paths) {
                cancel.ThrowIfCancellationRequested();
                bool isZip=!Directory.Exists(path) && (File.Exists(path) || path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase));
                var src=new Source(path,isZip,sources.Count+1);
                sources.Add(src);
                progress?.Report("正在读取  "+src.Name);
                try {
                    LocalOnly(path);
                    if(src.Zip) ReadZip(src);
                    else ReadDir(src);
                } catch(Exception e) when (!(e is OperationCanceledException)) {src.Warn(src.Name,e.Message,true);}
            }
            cancel.ThrowIfCancellationRequested();
            progress?.Report("正在整理文件关系…");
            return new Report(sources.ToArray());
        }
        void ReadDir(Source src)
        {
            var pending=new Stack<string>();pending.Push(src.Root);
            int visited=0;
            while(pending.Count>0) {
                string dir=pending.Pop();
                try {
                    CheckAttributes(File.GetAttributes(dir));
                    foreach(var path in Directory.EnumerateFileSystemEntries(dir)) {
                        cancel.ThrowIfCancellationRequested();
                        if(++visited>MaxFiles) {src.Warn(src.Name,"已达到每个来源 100,000 项的上限，其余项目未核实",true);return;}
                        string rel=path.Substring(src.Root.Length).TrimStart('\\');
                        try {
                            var a=File.GetAttributes(path);CheckAttributes(a);
                            if((a&FileAttributes.Directory)!=0) { pending.Push(path);continue; }
                            if(!Safe(rel)) throw new IOException("路径不适用于 Windows");
                            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,131072,FileOptions.SequentialScan))
                                src.Files.Add(Digest(input,src,rel,input.Length));
                        } catch(Exception ex) when (!(ex is OperationCanceledException)) {src.Warn(rel,ex.Message);}
                    }
                } catch(Exception e) when (!(e is OperationCanceledException)) {
                    bool isRoot=string.Equals(dir,src.Root,StringComparison.OrdinalIgnoreCase);
                    string relDir=isRoot ? src.Name : dir.Substring(src.Root.Length).TrimStart('\\');
                    src.Warn(relDir,e.Message,isRoot);
                }
            }
        }
        internal static string Rel(string raw) => raw.Replace('/','\\');
        void ReadZip(Source src)
        {
            using(var arc=new Archive(src.Root)) {
                var files=arc.Zip.Entries;
                var names=files.GroupBy(z=>Rel(z.FullName).TrimEnd('\\'),StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.OrdinalIgnoreCase);
                var filePaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var parentDirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var entry in files) {
                    string raw=Rel(entry.FullName);
                    bool isDir=raw.EndsWith("\\",StringComparison.Ordinal) && entry.Length==0;
                    string norm=isDir ? raw.Substring(0,raw.Length-1) : raw;
                    if(!isDir) filePaths.Add(norm);
                    int pos=0;
                    while((pos=norm.IndexOf('\\',pos))>=0) {
                        if(pos>0) parentDirs.Add(norm.Substring(0,pos));
                        pos++;
                    }
                }
                long remaining=ZipBudget;
                for(int i=0;i<files.Count;i++) {
                    cancel.ThrowIfCancellationRequested();
                    var z=files[i];var header=arc.Headers[i];
                    string rel=Rel(z.FullName);
                    try {
                        bool dir=rel.EndsWith("\\",StringComparison.Ordinal) && z.Length==0;
                        string test=dir ? rel.Substring(0,rel.Length-1) : rel;
                        if(!Safe(test)) throw new InvalidDataException("不安全或不可移植的路径");
                        if(names[test]!=1) throw new InvalidDataException("路径重复或仅大小写不同");
                        if(!dir && parentDirs.Contains(test)) throw new InvalidDataException("路径与同名目录冲突");
                        for(int pos=0;(pos=test.IndexOf('\\',pos))>=0;pos++) {
                            if(pos>0 && filePaths.Contains(test.Substring(0,pos)))
                                throw new InvalidDataException("上级路径与同名文件冲突");
                        }
                        if(((z.ExternalAttributes>>16)&0xF000)==0xA000 || (z.ExternalAttributes&0x400)!=0)
                            throw new InvalidDataException("压缩包内链接未读取");
                        if(dir) continue;
                        if((header.Flags&1)!=0 || (header.Method!=0 && header.Method!=8)) throw new InvalidDataException("加密或不支持的压缩方式");
                        if(z.Length<0 || z.Length>ZipItemLimit || z.Length>remaining) throw new InvalidDataException("超出读取上限（单项 8 GB，每个包合计 32 GB）");
                        remaining-=z.Length;
                        using(var data=z.Open()) src.Files.Add(Digest(data,src,rel,z.Length,i,header.Crc));
                    } catch(Exception e) when (!(e is OperationCanceledException)) {src.Warn(rel,e.Message);}
                }
            }
        }
        internal Entry Digest(Stream input,Source src,string relative,long length,int index=-1,uint? expected=null,Stream output=null)
        {
            long read=0;
            uint crc=uint.MaxValue;
            using(var sha=SHA256.Create())
            using(var text=length<=2*1024*1024 && output==null ? new MemoryStream():null) {
                while(true) {
                    cancel.ThrowIfCancellationRequested();
                    int n=input.Read(buffer,0,buffer.Length);
                    if(n==0) break;
                    if(read>length-n) throw new InvalidDataException("文件大小与记录不符");
                    if(expected.HasValue) crc=Crc.Update(crc,buffer,n);
                    sha.TransformBlock(buffer,0,n,null,0);
                    output?.Write(buffer,0,n); text?.Write(buffer,0,n);
                    read+=n;numBytes+=n;
                    if(progress!=null && clock.ElapsedMilliseconds>=140) {
                        progress.Report(numFiles.ToString("N0")+" 个文件   ·   "+Desktop.Size(numBytes)+"   /   "+relative);clock.Restart();
                    }
                }
                if(read!=length || (expected.HasValue && expected.Value!=~crc)) throw new InvalidDataException("长度或 CRC 校验失败");
                sha.TransformFinalBlock(Array.Empty<byte>(),0,0);numFiles++;
                var item=new Entry {Owner=src,Rel=relative,Index=index,Hash=Hex(sha.Hash),Size=read};
                if(text!=null && read>0) {
                    try {
                        var s=StrictUtf8.GetString(text.GetBuffer(),0,(int)read);
                        if(s.IndexOf('\0')<0 && (s.Contains("\n") || s.Contains("\r"))) {
                            sha.Initialize();
                            item.TextHash=s.Contains("\r\n") ? Hex(sha.ComputeHash(StrictUtf8.GetBytes(s.Replace("\r\n","\n")))) : item.Hash;
                        }
                    } catch(DecoderFallbackException) { }
                }
                return item;
            }
        }
        static string Hex(byte[] hash) => BitConverter.ToString(hash).Replace("-","");
    }
}

