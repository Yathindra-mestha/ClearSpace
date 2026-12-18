using System.IO;
using System.Security.Cryptography;
using static System.Environment;
using static System.IO.Path;

namespace ClearSpace;

record Item(string Path, long Bytes, DateTime Stamp, DateTime Access, DateTime Created)
{
    public bool Picked { get; set; }
    public bool Removed { get; set; }
    public string? Issue { get; set; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Size => Scanner.Format(Bytes);
    public DateTime Last => Access.ToLocalTime();
    public DateTime Modified => Stamp.ToLocalTime();
    public DateTime Creation => Created.ToLocalTime();
}

record Group(string Source, string Effect, List<Item> Files, Item? Keep=null, string? Digest=null)
{
    public string Selected => Files.Count(f=>f.Picked).ToString("N0");
    public long Bytes => Files.Sum(f => f.Bytes);
    public string Size => Scanner.Format(Bytes);
    public string Count => Files.Count.ToString("N0");
}

class Scanner(CancellationToken token = default)
{
    public int Skipped;
    public int Uncertain;
    public bool DatesUnavailable;
    static DateTime? ProfileStart()
    {
        try
        {
            var profile=new DirectoryInfo(GetFolderPath(SpecialFolder.UserProfile));
            if(!profile.Exists || profile.CreationTimeUtc<=DateTime.FromFileTimeUtc(0)) return null;
            return profile.CreationTimeUtc;
        }
        catch { return null; }
    }

    static bool AccessTracking(string path)
    {
        try
        {
            var drive=new DriveInfo(path);
            if(drive.DriveType!=DriveType.Fixed || drive.DriveFormat!="NTFS") return false;
            var flag=Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\FileSystem",
                "NtfsDisableLastAccessUpdate", null);
            return flag is int value && (value & 1)==0;
        }
        catch { return false; }
    }

    // File timestamps are evidence of filesystem activity, never proof of human use.
    static bool Consistent(Item f,DateTime floor,DateTime now) =>
        f.Created>=floor && f.Stamp>=floor && f.Access>=f.Created &&
        f.Access>=f.Stamp && f.Access<=now;
    readonly HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
    readonly List<Group> groups = [];
    static string Local => GetFolderPath(SpecialFolder.LocalApplicationData);
    static string Windows => GetFolderPath(SpecialFolder.Windows);
    public static string Format(long n)
    {
        double v = n;
        int i = 0;
        while (v >= 1024 && i < 4) { v /= 1024; i++; }
        return $"{v:0.##} {new[]{"B","KB","MB","GB","TB"}[i]}";
    }

    static bool Link(FileSystemInfo f) => f.Attributes.HasFlag(FileAttributes.ReparsePoint);
    static bool Plain(DirectoryInfo? d)
    {
        for (; d != null; d = d.Parent)
            if (!d.Exists || Link(d)) return false;
        return true;
    }

    IEnumerable<DirectoryInfo> Children(string root)
    {
        try
        {
            var d = new DirectoryInfo(root);
            if (Plain(d)) return d.GetDirectories().Where(x => !Link(x)).ToList();
        }
        catch { Skipped++; }
        return [];
    }

    IEnumerable<Item> Walk(string root, string pattern = "*", bool recursive = true)
    {
        if (!IsPathFullyQualified(root) || !Plain(new DirectoryInfo(root))) yield break;
        var stack = new Stack<DirectoryInfo>();
        stack.Push(new(root));
        while (stack.TryPop(out var dir))
        {
            token.ThrowIfCancellationRequested();
            FileSystemInfo[] entries;
            try
            {
                if (Link(dir)) continue;
                entries = dir.GetFileSystemInfos();
            }
            catch { Skipped++; continue; }
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();
                Item item;
                try
                {
                    if (entry is DirectoryInfo sub)
                    {
                        if (recursive && !Link(sub)) stack.Push(sub);
                        continue;
                    }
                    var f = (FileInfo)entry;
                    if (pattern == "temp")
                    {
                        if (!f.Extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase) &&
                            !f.Extension.Equals(".temp", StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    else if (pattern != "*" && !System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, f.Name, true)) continue;
                    if ((f.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline |
                        FileAttributes.System | FileAttributes.Encrypted)) != 0) continue;
                    item = new(f.FullName, f.Length, f.LastWriteTimeUtc, f.LastAccessTimeUtc, f.CreationTimeUtc);
                }
                catch { Skipped++; continue; }
                yield return item;
            }
        }
    }

    void Add(string name, string effect, string root, int days = 1, string pattern = "*", bool deep = true)
    {
        var limit = DateTime.UtcNow.AddDays(-days);
        token.ThrowIfCancellationRequested();
        var files = Walk(root, pattern, deep).Where(f => f.Stamp < limit && seen.Add(f.Path)).ToList();
        if (files.Count == 0) return;
        var group = groups.Find(g => g.Source == name);
        if (group == null) groups.Add(new(name, effect, files));
        else group.Files.AddRange(files);
    }

    public List<Group> Junk(bool prefetch)
    {
        const string temp = "Temporary files older than 7 days. Finish installs first.";
        // Avoid treating every document or extracted project in Temp as disposable.
        Add("User temp • %temp%", temp, Combine(Local,"Temp"), 7, "temp");
        Add("Windows temp", temp, Combine(Windows,"Temp"), 7, "temp");
        if (prefetch) Add("Windows Prefetch", "Apps may start slower until Windows rebuilds this.", Combine(Windows,"Prefetch"), 7, "*.pf", false);
        Add("Thumbnails", "Folder previews will reload.", Combine(Local,@"Microsoft\Windows\Explorer"), 1,"thumbcache_*.db",false);
        Add("Crash dumps", "Old troubleshooting data will be lost.", Combine(Local,"CrashDumps"), 14,"*.dmp");
        foreach (var path in new[]{Local,GetFolderPath(SpecialFolder.CommonApplicationData)})
            Add("Windows error reports","Archived diagnostics will be lost.",Combine(path,@"Microsoft\Windows\WER\ReportArchive"),14);
        foreach (var path in new[]{@"NVIDIA\DXCache",@"NVIDIA\GLCache",@"NVIDIA\ComputeCache",@"NVIDIA Corporation\NV_Cache",@"AMD\DxCache",@"AMD\GLCache",@"AMD\VkCache","D3DSCache",@"Intel\ShaderCache"})
            Add(path == "D3DSCache" ? "DirectX shaders" : path.Replace("\\"," • "), "Shaders rebuild. Games may stutter briefly.",Combine(Local,path));
        const string web = "Pages may reload more slowly. Sign-in data is excluded.";
        foreach (var (name,path) in new[]{("Chrome",@"Google\Chrome"),("Edge",@"Microsoft\Edge"),("Brave",@"BraveSoftware\Brave-Browser"),("Vivaldi","Vivaldi")})
            foreach (var d in Children(Combine(Local,path,"User Data")).Where(d=>d.Name=="Default" || d.Name.StartsWith("Profile ")))
                foreach (var cache in new[]{@"Cache\Cache_Data","Code Cache","GPUCache"})
                    Add(name+" • "+d.Name,web,Combine(d.FullName,cache));
        foreach (var d in Children(Combine(Local,@"Mozilla\Firefox\Profiles")))
            Add("Firefox",web,Combine(d.FullName,@"cache2\entries"));
        foreach(var app in new[]{"discord","Code","Slack"})
            foreach(var cache in new[]{@"Cache\Cache_Data","Code Cache","GPUCache"})
                Add(app=="Code"?"VS Code":app,"App content may reload.",Combine(GetFolderPath(SpecialFolder.ApplicationData),app,cache));
        return groups.OrderByDescending(g=>g.Bytes).ToList();
    }

    public List<Group> Personal(bool copies, IProgress<string> progress)
    {
        var roots = new[]{SpecialFolder.MyDocuments,SpecialFolder.MyPictures,SpecialFolder.MyVideos,
            SpecialFolder.MyMusic,SpecialFolder.DesktopDirectory}.Select(GetFolderPath)
            .Append(Combine(GetFolderPath(SpecialFolder.UserProfile),"Downloads"));
        var files = new List<Item>();
        var now=DateTime.UtcNow;
        var cutoff = now.AddDays(-180);
        var floor=ProfileStart();
        int scanned = 0;
        var visited = new List<string>();
        foreach (var root in roots.Where(IsPathFullyQualified).OrderBy(r=>r.Length))
        {
            if(!copies && (floor==null || !AccessTracking(root)))
            {
                DatesUnavailable=true;
                continue;
            }
            if (visited.Any(parent => root.StartsWith(parent, StringComparison.OrdinalIgnoreCase))) continue;
            visited.Add(TrimEndingDirectorySeparator(root) + DirectorySeparatorChar);
            progress.Report($"Checking {GetFileName(root)} • {scanned:N0} files checked");
            foreach (var file in Walk(root))
            {
                if (++scanned % 4096 == 0) progress.Report($"{scanned:N0} files checked");
                if(copies)
                {
                    if(file.Bytes>0) files.Add(file);
                }
                else if(!Consistent(file,floor!.Value,now)) Uncertain++;
                else if(file.Access<cutoff) files.Add(file);
            }
        }
        if (!copies)
        {
            files.Sort((a,b)=>b.Bytes.CompareTo(a.Bytes));
            if(files.Count>0) groups.Add(new("Older files","All three Windows timestamps exceed 180 days.",files));
            return groups;
        }
        progress.Report("Comparing files with matching sizes…");
        var candidates = files.GroupBy(f=>f.Bytes).Where(g=>g.Count()>1).SelectMany(g=>g).ToList();
        var first = Compare(candidates,true,progress);
        var large = first.Where(s=>s[0].Bytes>SampleLimit).SelectMany(s=>s).ToList();
        var matches = first.Where(s=>s[0].Bytes<=SampleLimit).Concat(Compare(large,false,progress));
        foreach(var set in matches.OrderByDescending(s=>s[0].Bytes))
        {
            var keep=set.OrderBy(f=>f.Stamp).ThenBy(f=>f.Path,StringComparer.OrdinalIgnoreCase).First();
            set.RemoveAll(f=>StringComparer.OrdinalIgnoreCase.Equals(f.Path,keep.Path));
            if(set.Count>0)
                groups.Add(new(keep.Name,"One copy protected. Only extras are listed.",set,keep,verified[keep.Path]));
        }
        return groups;
    }

    const int SampleLimit=128*1024;
    readonly Dictionary<string,string> verified=new(StringComparer.OrdinalIgnoreCase);
    List<List<Item>> Compare(List<Item> files,bool sample,IProgress<string> progress)
    {
        var buckets=new Dictionary<(long,string),List<Item>>();
        int done=0;
        string phase=sample?"Checking possible copies":"Verifying matches";
        if(files.Count>0) progress.Report($"{phase} • {files.Count:N0} files");
        var settings=new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=3};
        Parallel.ForEach(files,settings,() => new byte[SampleLimit],(file,_,buffer)=>
        {
            try
            {
                using var stream=new FileStream(file.Path,FileMode.Open,FileAccess.Read,FileShare.Read,1);
                if(stream.Length!=file.Bytes || File.GetLastWriteTimeUtc(stream.SafeFileHandle)!=file.Stamp)
                {
                    Interlocked.Increment(ref Skipped);
                    return buffer;
                }
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                if(sample && file.Bytes>SampleLimit)
                {
                    const int block=4096;
                    foreach(long offset in new[]{0L,file.Bytes/2-block/2,file.Bytes-block})
                    {
                        token.ThrowIfCancellationRequested();
                        stream.Position=offset;
                        stream.ReadExactly(buffer,0,block);
                        hash.AppendData(buffer,0,block);
                    }
                }
                else
                {
                    int n;
                    while((n=stream.Read(buffer))>0)
                    {
                        token.ThrowIfCancellationRequested();
                        hash.AppendData(buffer,0,n);
                    }
                }
                var key=(file.Bytes,Convert.ToHexString(hash.GetHashAndReset()));
                lock(buckets)
                {
                    if(!buckets.TryGetValue(key,out var list)) buckets[key]=list=[];
                    list.Add(file);
                    if(!sample || file.Bytes<=SampleLimit) verified[file.Path]=key.Item2;
                }
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                Interlocked.Increment(ref Skipped);
            }
            finally
            {
                int current=Interlocked.Increment(ref done);
                if(current%128==0) progress.Report($"{phase} • {current:N0} of {files.Count:N0}");
            }
            return buffer;
        },_=>{});
        return buckets.Values.Where(b=>b.Count>1).ToList();
    }

    public Task<(int count,long bytes)> RecycleAsync(List<Group> list,IProgress<string> progress)
    {
        var result=new TaskCompletionSource<(int,long)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>
        {
            try { result.SetResult(Recycle(list,progress)); }
            catch(Exception error) { result.SetException(error); }
        }) { IsBackground=true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    (int count,long bytes) Recycle(List<Group> list,IProgress<string> progress)
    {
        var floor=ProfileStart();
        var items=list.SelectMany(group=>group.Files.Select(file=>(group,file))).ToList();
        var roots=items.Select(pair=>GetPathRoot(pair.file.Path)!).Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(root=>root,root=>new DriveInfo(root).DriveType==DriveType.Fixed &&
                (list[0].Keep!=null || AccessTracking(root)),StringComparer.OrdinalIgnoreCase);
        var parallel=new ParallelOptions { MaxDegreeOfParallelism=3 };
        int processed=0;
        foreach(var batch in items.Chunk(96))
        {
            progress.Report($"Checking {processed+1:N0}–{processed+batch.Length:N0} of {items.Count:N0}");
            var groups=batch.Select(x=>x.group).Where(g=>g.Keep!=null).Distinct().ToArray();
            var held=new System.Collections.Concurrent.ConcurrentDictionary<Group,FileStream>();
            try
            {
                Parallel.ForEach(groups,parallel,g=>
                {
                    if(OpenRetained(g) is FileStream stream) held[g]=stream;
                });
                var valid=new bool[batch.Length];
                Parallel.For(0,batch.Length,parallel,i=>
                {
                    var (group,file)=batch[i];
                    if(!roots[GetPathRoot(file.Path)!]) return;
                    if(group.Keep!=null)
                    {
                        if(!held.ContainsKey(group)) return;
                    }
                    else if(floor==null || !Consistent(file,floor.Value,DateTime.UtcNow) ||
                        file.Access>=DateTime.UtcNow.AddDays(-180)) return;
                    try { valid[i]=CanRecycle(file,group,true); }
                    catch(IOException) {}
                    catch(UnauthorizedAccessException) {}
                });
                var ready=new List<Item>();
                for(int i=0;i<batch.Length;i++)
                {
                    if(!valid[i]) continue;
                    var (group,file)=batch[i];
                    try { if(CanRecycle(file,group,false)) ready.Add(file); }
                    catch(IOException) {}
                    catch(UnauthorizedAccessException) {}
                }
                progress.Report($"Recycling files • {processed:N0} of {items.Count:N0} processed");
                if(!RecycleBatch.Move(ready)) break;
                processed+=batch.Length;
            }
            finally { foreach(var handle in held.Values) handle.Dispose(); }
        }
        var removed=items.Where(x=>x.file.Removed).ToList();
        Skipped=items.Count-removed.Count;
        return (removed.Count,removed.Sum(x=>x.file.Bytes));
    }

    static FileStream? OpenRetained(Group group)
    {
        if(group.Keep is not Item keep) return null;
        FileStream? stream=null;
        try
        {
            var info=new FileInfo(keep.Path);
            if(!Plain(info.Directory) || Link(info)) return null;
            stream=File.OpenRead(keep.Path);
            if(stream.Length==keep.Bytes && Convert.ToHexString(SHA256.HashData(stream))==group.Digest)
                return stream;
        }
        catch(IOException) {}
        catch(UnauthorizedAccessException) {}
        stream?.Dispose();
        return null;
    }

    static bool CanRecycle(Item file,Group group,bool verify)
    {
        var info=new FileInfo(file.Path);
        if(!file.Picked || !Plain(info.Directory) || Link(info) || info.IsReadOnly ||
            info.Length!=file.Bytes || info.LastWriteTimeUtc!=file.Stamp ||
            info.CreationTimeUtc!=file.Created) return false;
        if(group.Keep==null && info.LastAccessTimeUtc!=file.Access) return false;
        if(!verify) return true;
        using var handle=info.Open(FileMode.Open,FileAccess.Read,FileShare.None);
        return group.Keep==null || Convert.ToHexString(SHA256.HashData(handle))==group.Digest;
    }

    public (int count,long bytes) Clean(List<Group> list, IProgress<string>? progress=null)
    {
        int count=0;
        long total=0;
        int done=0, length=list.Sum(g=>g.Files.Count);
        Parallel.ForEach(list.SelectMany(g=>g.Files), new ParallelOptions { MaxDegreeOfParallelism=Math.Clamp(Environment.ProcessorCount/2,4,8) }, f =>
        {
            f.Issue=FileRemoval.Delete(f);
            if (f.Issue==null)
            {
                f.Removed=true;
                Interlocked.Increment(ref count);
                Interlocked.Add(ref total,f.Bytes);
            }
            else Interlocked.Increment(ref Skipped);
            int current=Interlocked.Increment(ref done);
            if(current%128==0) progress?.Report($"{current:N0} of {length:N0} files processed");
        });
        return (count,total);
    }
}
