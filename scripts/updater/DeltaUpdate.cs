using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

// Delta mode is independent of the preserved, three-argument full ZIP installer.
internal static class DeltaUpdate
{
    internal const string Pending = "RU-UPDATE-PENDING.json", Ready = "RU-UPDATE-READY.txt";
    internal const string Releases = "https://github.com/chehlaooo/PathOfBuilding-PoE2-RU/releases/download/";
    const long MaxZip = 1073741824L, MaxExpanded = 4294967296L;
    const int MaxManifest = 16777216, MaxFiles = 20000;
    internal sealed class FileSpec { public string path; public string sha256; public long bytes; }
    internal sealed class Artifact { public string url; public string sha256; public long bytes; }
    internal sealed class Manifest
    {
        public int schema; public string application; public string fromTag; public string toTag;
        public List<FileSpec> baseFiles; public List<FileSpec> targetFiles;
        public Artifact delta; public Artifact full;
    }
    internal sealed class Plan
    {
        public string current; public string transaction; public string manifestSha;
        public string token; public int parentPid; public int pobPid;
        public string status; public List<string> applied = new List<string>();
        public List<string> changed = new List<string>(); public List<string> removed = new List<string>();
        public string error;
    }
    internal sealed class TransactionException : IOException
    {
        internal readonly string Transaction;
        internal readonly bool Restored;
        internal TransactionException(string path, bool restored, Exception cause)
            : base(restored ? "Обновление отменено, прежние управляемые файлы восстановлены." : "Нужна проверка восстановления; резерв сохранён.", cause)
        { Transaction = path; Restored = restored; }
    }
    sealed class ChildStillRunning : IOException { internal ChildStillRunning(Exception e) : base("Не удалось остановить запущенную этой попыткой PoB. Файлы не откатываются поверх работающего процесса.", e) {} }
    internal static string Sha(string file)
    {
        using (var h = SHA256.Create()) using (var s = File.OpenRead(L(file)))
            return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
    }
    static string L(string path) { return PoB2RUUpdater.LongPath(path); }
    internal static bool Tag(string tag) { return tag != null && Regex.IsMatch(tag, @"\Av\d+\.\d+\.\d+-ru\.\d+(?:-beta\.\d+)?\z"); }
    static bool Hash(string s) { return s != null && Regex.IsMatch(s, @"\A[0-9a-fA-F]{64}\z"); }
    static void Need(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = MaxManifest, RecursionLimit = 80 };
    internal static string Relative(string value)
    {
        Need(!String.IsNullOrEmpty(value) && value.Length <= 240 && value == value.Normalize(NormalizationForm.FormC), "Недопустимый или неоднозначный путь.");
        Need(!value.Contains("\\") && !value.Contains(":") && !Path.IsPathRooted(value), "В архиве разрешены только относительные пути с /.");
        string[] parts = value.Split('/');
        foreach (string p in parts)
        {
            Need(p.Length > 0 && p != "." && p != ".." && !p.EndsWith(".") && !p.EndsWith(" "), "Некорректный компонент пути.");
            Need(!p.Any(c => c < 32 || "<>\"|?*".Contains(c)), "Недопустимый символ пути.");
            Need(!Regex.IsMatch(p.Split('.')[0], @"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z", RegexOptions.IgnoreCase), "Зарезервированное Windows имя.");
        }
        string first = parts[0].ToLowerInvariant(), lower = value.ToLowerInvariant();
        Need(first != "profiles" && first != "installed.cfg" && first != "first.run" && first != "poe_api_response.json" && first != "builds" && first != "settings.xml" && first != "imgui.ini" && first != ".git" && first != ".codex" &&
             first != "screenshots" && !first.StartsWith(".pob-ru-") && first != Pending.ToLowerInvariant() && first != Ready.ToLowerInvariant(), "Пользовательские или служебные файлы нельзя обновлять.");
        Need(lower != "simplegraphic/simplegraphic.cfg" && !lower.StartsWith("simplegraphic/screenshots/") && !lower.EndsWith(".log"), "Файл состояния не входит в managed inventory.");
        return value;
    }
    static string At(string root, string relative) { return Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)); }
    static void SafeExistingPath(string root, string relative)
    {
        string current = Path.GetFullPath(root); Need(Directory.Exists(L(current)), "Не найдена папка приложения.");
        Need((File.GetAttributes(L(current)) & FileAttributes.ReparsePoint) == 0, "Папка приложения является ссылкой.");
        string[] parts = relative.Replace('\\', '/').Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            current = Path.Combine(current, parts[i]);
            if (!File.Exists(L(current)) && !Directory.Exists(L(current))) continue;
            var attr = File.GetAttributes(L(current));
            Need((attr & FileAttributes.ReparsePoint) == 0, "Ссылки/reparse points не обновляются: " + relative);
            if (i + 1 < parts.Length) Need((attr & FileAttributes.Directory) != 0, "Родитель пути является файлом: " + relative);
        }
    }
    static Dictionary<string,FileSpec> Index(List<FileSpec> files)
    {
        Need(files != null && files.Count > 0 && files.Count <= MaxFiles, "Некорректный managed inventory.");
        var index = new Dictionary<string,FileSpec>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var f in files)
        {
            Need(f != null, "Пустая запись inventory."); Relative(f.path);
            Need(Hash(f.sha256) && f.bytes >= 0 && f.bytes <= MaxZip, "Некорректные SHA/размер файла.");
            Need(!index.ContainsKey(f.path), "Повтор или case alias пути: " + f.path); index.Add(f.path, f);
            total = checked(total + f.bytes); Need(total <= MaxExpanded, "Inventory слишком велик.");
        }
        foreach (var p in index.Keys)
        {
            int slash = p.IndexOf('/');
            while (slash >= 0) { Need(!index.ContainsKey(p.Substring(0, slash)), "Конфликт file/directory: " + p); slash = p.IndexOf('/', slash + 1); }
        }
        return index;
    }
    static void Asset(Artifact asset, string tag)
    {
        Need(asset != null && Hash(asset.sha256) && asset.bytes > 0 && asset.bytes <= MaxZip, "Некорректный asset digest/размер.");
        Uri u; Need(Uri.TryCreate(asset.url, UriKind.Absolute, out u) && u.Scheme == "https" && u.IsDefaultPort && String.IsNullOrEmpty(u.UserInfo) && String.IsNullOrEmpty(u.Query) && String.IsNullOrEmpty(u.Fragment), "Некорректный URL asset.");
        string prefix = Releases + tag + "/";
        Need(asset.url.StartsWith(prefix, StringComparison.Ordinal) && Regex.IsMatch(asset.url.Substring(prefix.Length), @"\A[A-Za-z0-9._-]+\.zip\z"), "Asset должен принадлежать точному тегу нашего репозитория.");
    }
    internal static Manifest ReadManifest(string path, string expectedSha, string targetTag)
    {
        Need(Hash(expectedSha) && Tag(targetTag), "Некорректный pin manifest.");
        Need(new FileInfo(L(path)).Length <= MaxManifest && Sha(path).Equals(expectedSha, StringComparison.OrdinalIgnoreCase), "SHA-256 manifest не совпадает.");
        var m = Json.Deserialize<Manifest>(File.ReadAllText(L(path), Encoding.UTF8)); ValidateManifest(m, targetTag); return m;
    }
    internal static void ValidateManifest(Manifest m, string targetTag)
    {
        Need(m != null && m.schema == 1 && (m.application == null || m.application == "PoB2-RU") && Tag(m.fromTag) && Tag(m.toTag) && m.toTag == targetTag && m.fromTag != m.toTag, "Версия или схема manifest не совпадает.");
        var b = Index(m.baseFiles); var t = Index(m.targetFiles);
        foreach (string p in t.Keys) if (b.ContainsKey(p)) Need(b[p].path == t[p].path, "Изменение регистра managed пути запрещено.");
        Need(b.ContainsKey(PoB2RUUpdater.ProgramName) && t.ContainsKey(PoB2RUUpdater.ProgramName) && b.ContainsKey("RU-VERSION.json") && t.ContainsKey("RU-VERSION.json"), "В inventory отсутствует приложение/версия.");
        Asset(m.delta, m.toTag); Asset(m.full, m.toTag);
        Need(m.full.url == Releases + m.toTag + "/PoB2-RU-" + m.toTag.Substring(1) + "-Windows.zip", "Неверное имя полного архива.");
    }
    static bool Same(FileSpec a, FileSpec b) { return a.bytes == b.bytes && a.sha256.Equals(b.sha256, StringComparison.OrdinalIgnoreCase); }
    internal static List<FileSpec> Changed(Manifest m)
    {
        var b = Index(m.baseFiles); return m.targetFiles.Where(f => !b.ContainsKey(f.path) || !Same(b[f.path],f)).OrderBy(f => f.path, StringComparer.Ordinal).ToList();
    }
    internal static List<FileSpec> Removed(Manifest m)
    {
        var t = Index(m.targetFiles); return m.baseFiles.Where(f => !t.ContainsKey(f.path)).OrderBy(f => f.path, StringComparer.Ordinal).ToList();
    }
    static void Match(string root, FileSpec f)
    {
        SafeExistingPath(root,f.path); string p = At(root,f.path);
        Need(File.Exists(L(p)) && new FileInfo(L(p)).Length == f.bytes && Sha(p).Equals(f.sha256,StringComparison.OrdinalIgnoreCase), "Файл исходной версии изменён/отсутствует: " + f.path);
    }
    static string Version(string current)
    {
        var v = Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(L(Path.Combine(current,"RU-VERSION.json")),Encoding.UTF8));
        Need(v != null && v.ContainsKey("tag"), "Не найдена версия установленной PoB."); return Convert.ToString(v["tag"]);
    }
    internal static void EnsureClosed(string current)
    {
        string expected=Path.GetFullPath(Path.Combine(current,PoB2RUUpdater.ProgramName));
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(PoB2RUUpdater.ProgramName)))
        {
            using(p)
            {
                try{if(p.HasExited)continue;Need(!String.Equals(Path.GetFullPath(p.MainModule.FileName),expected,StringComparison.OrdinalIgnoreCase),"PoB в этой папке снова открыта. Закройте её и повторите обновление.");}
                catch(InvalidOperationException){if(!p.HasExited)throw;}
            }
        }
    }
    internal static void Preflight(string current, Manifest m)
    {
        ValidateManifest(m,m.toTag); current = Path.GetFullPath(current);
        SafeExistingPath(current,"RU-VERSION.json"); Need(Version(current) == m.fromTag, "Обновление рассчитано на другую исходную версию; установка не началась.");
        Need(!File.Exists(L(Path.Combine(current,Pending))) && !Directory.Exists(L(Path.Combine(current,Pending))) && !File.Exists(L(Path.Combine(current,Ready))) && !Directory.Exists(L(Path.Combine(current,Ready))), "Найден незавершённый update handshake; требуется проверка предыдущей попытки.");
        foreach (var f in m.baseFiles) Match(current,f);
        var b = Index(m.baseFiles);
        foreach (var f in m.targetFiles)
        {
            SafeExistingPath(current,f.path); string p=At(current,f.path);
            Need(!Directory.Exists(L(p)), "На месте managed файла находится папка: " + f.path);
            if (!b.ContainsKey(f.path)) Need(!File.Exists(L(p)), "Неизвестный пользовательский файл конфликтует с обновлением: " + f.path);
        }
    }
    internal static void StageZip(string zip, string stage, Manifest m)
    {
        Need(new FileInfo(L(zip)).Length == m.delta.bytes && Sha(zip).Equals(m.delta.sha256,StringComparison.OrdinalIgnoreCase), "Digest/размер delta ZIP не совпадает.");
        var expected = Changed(m).ToDictionary(f=>f.path, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(L(stage));
        using(var archive=ZipFile.OpenRead(L(zip)))
        {
            Need(archive.Entries.Count == expected.Count && archive.Entries.Count <= MaxFiles,"Delta ZIP должен содержать ровно changed/new files.");
            foreach(var e in archive.Entries)
            {
                string name=Relative(e.FullName); Need(seen.Add(name),"Повтор ZIP entry.");
                Need(expected.ContainsKey(name) && expected[name].path==name,"Лишний/неверный ZIP entry: "+name);
                Need(((e.ExternalAttributes>>16)&0xF000)!=0xA000,"ZIP symlink запрещён.");
                var spec=expected[name]; Need(e.Length==spec.bytes,"Неверный размер ZIP entry.");
                string p=At(stage,name);Directory.CreateDirectory(L(Path.GetDirectoryName(p)));
                using(var input=e.Open())using(var output=new FileStream(L(p),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    byte[] buffer=new byte[65536];long received=0;int n;
                    while((n=input.Read(buffer,0,buffer.Length))>0){received+=n;Need(received<=spec.bytes,"ZIP entry превышает лимит.");output.Write(buffer,0,n);}
                    Need(received==spec.bytes,"Неполный ZIP entry.");
                }
                Match(stage,spec);
            }
        }
        Need(seen.Count==expected.Count,"Неполный delta ZIP.");
    }
    static void WritePlan(Plan plan)
    {
        string file=Path.Combine(plan.transaction,"transaction.json"), temp=file+".tmp";
        File.WriteAllText(L(temp),Json.Serialize(plan),Encoding.UTF8);
        if(File.Exists(L(file)))File.Replace(L(temp),L(file),null);else File.Move(L(temp),L(file));
    }
    static void ReplaceFrom(string source, string target)
    {
        Directory.CreateDirectory(L(Path.GetDirectoryName(target)));string temp=Path.Combine(Path.GetDirectoryName(target),".pob-ru-tmp-"+Guid.NewGuid().ToString("N"));
        try {File.Copy(L(source),L(temp),false);if(File.Exists(L(target)))File.Replace(L(temp),L(target),null);else File.Move(L(temp),L(target));}
        finally{if(File.Exists(L(temp)))File.Delete(L(temp));}
    }
    internal static void Apply(string current,string transaction,Manifest m,Action<string,string,string> confirmedLaunch,Action<string,string> inject)
    {
        EnsureClosed(current);Preflight(current,m);var b=Index(m.baseFiles);var changed=Changed(m);var removed=Removed(m);string payload=Path.Combine(transaction,"payload"),backup=Path.Combine(transaction,"backup");
        foreach(var f in changed)Match(payload,f); // Whole stage verified before the first backup or managed write.
        var plan=new Plan{current=Path.GetFullPath(current),transaction=Path.GetFullPath(transaction),token=Guid.NewGuid().ToString("N"),status="PREFLIGHT_COMPLETE",changed=changed.Select(f=>f.path).ToList(),removed=removed.Select(f=>f.path).ToList()};
        WritePlan(plan);Directory.CreateDirectory(L(backup));
        foreach(string path in plan.changed.Concat(plan.removed).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if(!b.ContainsKey(path))continue;Match(current,b[path]);string dest=At(backup,path);Directory.CreateDirectory(L(Path.GetDirectoryName(dest)));File.Copy(L(At(current,path)),L(dest),false);Match(backup,b[path]);
        }
        plan.status="BACKUP_COMPLETE";WritePlan(plan);EnsureClosed(current);bool acknowledged=false;
        try
        {
            foreach(var f in changed)
            {
                SafeExistingPath(current,f.path);if(b.ContainsKey(f.path))Match(current,b[f.path]);else Need(!File.Exists(L(At(current,f.path))),"Новый путь занят.");
                ReplaceFrom(At(payload,f.path),At(current,f.path));plan.applied.Add(f.path);WritePlan(plan);Match(current,f);
                if(inject!=null)inject("copy",f.path);
            }
            foreach(var f in removed)
            {
                Match(current,f);File.Delete(L(At(current,f.path)));plan.applied.Add(f.path);WritePlan(plan);if(inject!=null)inject("delete",f.path);
            }
            foreach(var f in m.targetFiles)Match(current,f);Need(Version(current)==m.toTag,"Версия после apply неверна.");
            plan.status="AWAITING_FIRST_FRAME";WritePlan(plan);
            File.WriteAllText(L(Path.Combine(current,Pending)),Json.Serialize(new{schema=1,toTag=m.toTag,nonce=plan.token}),Encoding.UTF8);
            if(inject!=null)inject("launch",PoB2RUUpdater.ProgramName);
            confirmedLaunch(current,m.toTag,plan.token);acknowledged=true;
            Need(File.Exists(L(Path.Combine(current,Ready))) && File.ReadAllText(L(Path.Combine(current,Ready)),Encoding.UTF8).Trim()==plan.token,"Первый успешный кадр не подтверждён.");
            File.Delete(L(Path.Combine(current,Pending)));File.Delete(L(Path.Combine(current,Ready)));
            plan.status="COMMITTED";WritePlan(plan);
        }
        catch(Exception error)
        {
            plan.error=error.ToString();bool restored=false;
            try
            {
                if(acknowledged)throw new IOException("Первый кадр подтверждён; резерв сохранён из-за ошибки финальной квитанции. Не откатывайте поверх работающей PoB.",error);
                if(error is ChildStillRunning)throw new IOException("Процесс ещё работает; используйте сохранённый резерв после закрытия PoB.",error);
                foreach(string path in plan.applied.AsEnumerable().Reverse())
                {
                    SafeExistingPath(current,path);
                    if(b.ContainsKey(path)){Match(backup,b[path]);ReplaceFrom(At(backup,path),At(current,path));}
                    else if(File.Exists(L(At(current,path))))File.Delete(L(At(current,path)));
                }
                foreach(var f in m.baseFiles)Match(current,f);
                File.Delete(L(Path.Combine(current,Pending)));File.Delete(L(Path.Combine(current,Ready)));
                restored=true;plan.status="ROLLED_BACK";
            }
            catch(Exception rollback){plan.status="RECOVERY_REQUIRED";plan.error+="\nROLLBACK: "+rollback;}
            WritePlan(plan);throw new TransactionException(transaction,restored,error);
        }
        // The running helper remains beside the small COMMITTED journal. No old full installation remains.
        // Only confirmed success permits deletion of the changed-file backup.
        try{Directory.Delete(L(backup),true);Directory.Delete(L(payload),true);string zip=Path.Combine(transaction,"delta.zip");if(File.Exists(L(zip)))File.Delete(L(zip));}
        catch(Exception cleanup){Console.WriteLine("Обновление подтверждено; временный каталог можно удалить позже: "+transaction+" ("+cleanup.Message+")");}
    }
    internal static void LaunchAndConfirm(string current,string tag,string nonce)
    {
        Process child=null;
        try
        {
            child=Process.Start(new ProcessStartInfo(Path.Combine(current,PoB2RUUpdater.ProgramName)){WorkingDirectory=current,UseShellExecute=false});
            Need(child!=null,"Windows не запустила PoB.");var timer=Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<60000)
            {
                Need(!child.HasExited,"Новая PoB завершилась до подтверждения первого кадра.");
                string ready=Path.Combine(current,Ready);
                if(File.Exists(L(ready)) && File.ReadAllText(L(ready),Encoding.UTF8).Trim()==nonce){Thread.Sleep(250);Need(!child.HasExited,"Новая PoB завершилась после первого кадра.");return;}
                Thread.Sleep(100);
            }
            throw new TimeoutException("Новая PoB не подтвердила первый успешный кадр за 60 секунд.");
        }
        catch(Exception initial)
        {
            if(child!=null)
            {
                try{if(!child.HasExited){child.Kill();if(!child.WaitForExit(10000))throw new IOException("Остановка не подтверждена.");}}
                catch(Exception stop){throw new ChildStillRunning(new AggregateException(initial,stop));}
            }
            throw;
        }
        finally{if(child!=null)child.Dispose();}
    }
    static void AllowedRedirect(Uri url)
    {
        Need(url.Scheme=="https" && url.IsDefaultPort && String.IsNullOrEmpty(url.UserInfo) && (url.Host=="github.com" || url.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)),"Недопустимый redirect загрузки.");
    }
    internal static void Fetch(string url,string destination,long maximum,long expected)
    {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;Uri uri=new Uri(url);var timer=Stopwatch.StartNew();
        for(int redirect=0;redirect<7;redirect++)
        {
            AllowedRedirect(uri);var request=(HttpWebRequest)WebRequest.Create(uri);request.AllowAutoRedirect=false;request.Timeout=30000;request.ReadWriteTimeout=30000;request.UserAgent="PoB2RUUpdater/1";
            using(var response=(HttpWebResponse)request.GetResponse())
            {
                int status=(int)response.StatusCode;
                if(status>=300&&status<=399){uri=new Uri(uri,response.Headers["Location"]);continue;}
                Need(status==200,"Загрузка вернула не HTTP200.");Need(response.ContentLength<=maximum,"Слишком большой ответ.");
                if(expected>0&&response.ContentLength>=0)Need(response.ContentLength==expected,"Неверный Content-Length.");
                using(var input=response.GetResponseStream())using(var file=new FileStream(L(destination),FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var progress=new PoB2RUUpdater.DownloadProgress(Console.Out,!Console.IsOutputRedirected))
                {
                    byte[] buffer=new byte[65536];long count=0;int n;
                    while((n=input.Read(buffer,0,buffer.Length))!=0){Need(timer.Elapsed.TotalMinutes<=20,"Загрузка превысила 20 минут.");count+=n;Need(count<=maximum&&(expected<=0||count<=expected),"Ответ превышает ожидаемый размер.");file.Write(buffer,0,n);progress.Report(count,expected,false);}
                    Need(expected<=0||count==expected,"Загрузка неполная.");progress.Report(count,expected,true);
                }
                return;
            }
        }
        throw new IOException("Слишком много перенаправлений.");
    }
    static Process Pob(int pid,string current)
    {
        var p=Process.GetProcessById(pid);
        try{Need(String.Equals(p.MainModule.FileName,Path.Combine(current,PoB2RUUpdater.ProgramName),StringComparison.OrdinalIgnoreCase),"PID не принадлежит этой PoB.");return p;}
        catch{p.Dispose();throw;}
    }
    static string Quote(string s) { Need(!s.Contains("\""),"Недопустимый аргумент.");return "\""+s+"\""; }
    internal static bool TryFullFallback(string current, Manifest m, string pid, Action<string[]> runFull)
    {
        SafeExistingPath(current,"RU-VERSION.json");
        if(Version(current)==m.fromTag)return false;
        Console.WriteLine("Для этой исходной версии нет delta. Автоматически загружается полный проверенный выпуск в соседнюю папку; прежняя папка сохраняется.");
        runFull(new[]{m.toTag,m.full.sha256,pid});return true;
    }
    internal static void Run(string[] args)
    {
        Need(args.Length==4&&args[0]=="--delta"&&Tag(args[1])&&Hash(args[2]),"Неверные параметры delta update.");int pid;Need(Int32.TryParse(args[3],out pid)&&pid>0,"Неверный PID.");
        string current=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        string mutex="Local\\PoB2RUDelta-"+BitConverter.ToString(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(current.ToUpperInvariant()))).Replace("-","");bool first;
        using(var gate=new Mutex(true,mutex,out first))
        {
            Need(first,"Обновление этой папки уже выполняется.");
            using(var pob=Pob(pid,current))
            {
                string transaction=Path.Combine(Directory.GetParent(current).FullName,".pob-ru-update-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(L(transaction));
                string manifestPath=Path.Combine(transaction,"manifest.json");
                Fetch(Releases+args[1]+"/Update-"+args[1]+".json",manifestPath,MaxManifest,-1);
                Manifest m=ReadManifest(manifestPath,args[2],args[1]);
                if(TryFullFallback(current,m,args[3],PoB2RUUpdater.Run))
                {Directory.Delete(L(transaction),true);return;}
                Preflight(current,m);
                string zip=Path.Combine(transaction,"delta.zip");Fetch(m.delta.url,zip,MaxZip,m.delta.bytes);StageZip(zip,Path.Combine(transaction,"payload"),m);
                Console.WriteLine("Delta проверена. Сохраните билд и закройте PoB. Установщик ожидает закрытия до 30 минут.");
                Need(pob.WaitForExit(1800000),"PoB не закрыта; managed files не изменялись.");Preflight(current,m);
                string helper=Path.Combine(transaction,"updater-helper.exe");string own=Process.GetCurrentProcess().MainModule.FileName;
                File.Copy(L(own),L(helper),false);
                Need(File.Exists(L(own+".config")),"Не найдена конфигурация .NET updater; установка не началась.");
                File.Copy(L(own+".config"),L(helper+".config"),false);
                var plan=new Plan{current=current,transaction=transaction,manifestSha=args[2],token=Guid.NewGuid().ToString("N"),parentPid=Process.GetCurrentProcess().Id,pobPid=pid,status="STAGED"};
                string bootstrap=Path.Combine(transaction,"bootstrap.json");File.WriteAllText(L(bootstrap),Json.Serialize(plan),Encoding.UTF8);
                var start=new ProcessStartInfo(helper,"--apply-delta "+Quote(bootstrap)+" "+plan.token){WorkingDirectory=transaction,UseShellExecute=false};
                using(var child=Process.Start(start)){Need(child!=null,"Не удалось запустить временный helper.");}
                Console.WriteLine("Проверенные файлы переданы временному установщику. Он обновит эту же папку и подтвердит первый кадр PoB.");
            }
        }
    }
    internal static void RunHelper(string[] args)
    {
        Need(args.Length==3&&args[0]=="--apply-delta"&&Regex.IsMatch(args[2],"\\A[0-9a-f]{32}\\z"),"Неверный helper token.");
        string bootstrap=Path.GetFullPath(args[1]);var plan=Json.Deserialize<Plan>(File.ReadAllText(L(bootstrap),Encoding.UTF8));
        Need(plan!=null&&plan.token==args[2]&&Path.GetFullPath(plan.transaction)==Path.GetDirectoryName(bootstrap)&&Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))==Path.GetFullPath(plan.transaction),"Неверное расположение helper.");
        Need(Path.GetFileName(plan.transaction).StartsWith(".pob-ru-update-",StringComparison.Ordinal)&&Directory.GetParent(Path.GetFullPath(plan.current)).FullName==Directory.GetParent(Path.GetFullPath(plan.transaction)).FullName,"Helper должен находиться рядом с приложением.");
        try{using(var parent=Process.GetProcessById(plan.parentPid)){Need(parent.WaitForExit(30000),"Исходный updater не закрылся.");}}catch(ArgumentException){}
        string mutex="Local\\PoB2RUDelta-"+BitConverter.ToString(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(plan.current.ToUpperInvariant()))).Replace("-","");bool first;
        using(var gate=new Mutex(true,mutex,out first))
        {
            Need(first,"Другая транзакция уже использует эту папку.");
            string manifest=Path.Combine(plan.transaction,"manifest.json");
            Need(new FileInfo(L(manifest)).Length<=MaxManifest,"Manifest слишком велик.");
            var raw=Json.Deserialize<Manifest>(File.ReadAllText(L(manifest),Encoding.UTF8));var m=ReadManifest(manifest,plan.manifestSha,raw.toTag);
            StageAlreadyPresent(plan.transaction,m);Apply(plan.current,plan.transaction,m,LaunchAndConfirm,null);
            Console.WriteLine("Готово. Обновлена та же папка, первый кадр новой PoB подтверждён: "+plan.current);
        }
    }
    static void StageAlreadyPresent(string transaction,Manifest m)
    {
        string zip=Path.Combine(transaction,"delta.zip");Need(new FileInfo(L(zip)).Length==m.delta.bytes&&Sha(zip).Equals(m.delta.sha256,StringComparison.OrdinalIgnoreCase),"Staged ZIP изменён.");
        foreach(var f in Changed(m))Match(Path.Combine(transaction,"payload"),f);
    }
    internal static string FailureMessage(Exception e)
    {
        var t=e as TransactionException;
        if(t!=null)return t.Message+"\nПричина: "+t.InnerException.Message+"\nРезерв и журнал: "+t.Transaction+"\nНе удаляйте этот каталог до проверки восстановления.";
        return "Delta update остановлено до подтверждённого успеха. Проверьте журнал попытки; не удаляйте её резерв.\nПричина: "+e.Message;
    }
}
