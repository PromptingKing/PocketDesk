// PocketDesk: ventana propia (no oficial) sobre el motor oficial claude.exe. C# 5, .NET Framework 4.x.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("PocketDesk")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Program
{
    [STAThread]
    static void Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs a)
        {
            byte[] b = Resource(new AssemblyName(a.Name).Name + ".dll");
            return b == null ? null : Assembly.Load(b);
        };
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Run();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run() { Application.Run(new MainForm()); }

    public static byte[] Resource(string name)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            if (s == null) return null;
            var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }
    }
}

class MainForm : Form
{
    const string Registry = "https://registry.npmjs.org/@anthropic-ai/claude-code-win32-x64/";
    readonly WebView2 web = new WebView2();
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
    string baseDir, dataDir, configDir, engine, gitBash, gitDir, pack;
    readonly object pluginLock = new object();
    bool shared;            // dentro de una carpeta ClaudeCodePortable: reutiliza su motor y su sesion
    bool busyDownload;
    Process proc;
    int generation;         // descarta la salida de procesos anteriores

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    public MainForm()
    {
        Text = "PocketDesk";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1180, 780);
        MinimumSize = new Size(640, 480);
        bool dark = false;
        try { dark = 0.Equals(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)); } catch { }
        BackColor = web.DefaultBackgroundColor = dark ? Color.FromArgb(0x26, 0x26, 0x24) : Color.FromArgb(0xfa, 0xf9, 0xf5);
        if (dark) try { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }
        web.Dock = DockStyle.Fill;
        Controls.Add(web);
        Load += OnLoad;
        FormClosing += delegate { StopEngine(); };
    }

    // ---------- arranque ----------
    void FindPaths()
    {
        baseDir = Path.GetDirectoryName(Application.ExecutablePath);
        dataDir = Path.Combine(baseDir, "PocketDesk-Data");
        try
        {
            Directory.CreateDirectory(dataDir);
            string t = Path.Combine(dataDir, ".w" + Process.GetCurrentProcess().Id);
            File.WriteAllText(t, "");
            File.Delete(t);
        }
        catch
        {
            dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PocketDesk-Data");
            Directory.CreateDirectory(dataDir);
        }
        string root = baseDir;
        // Enlace opcional a una carpeta ClaudeCodePortable; si no existe (otro PC), funciona de forma independiente.
        try
        {
            string l = File.ReadAllText(Path.Combine(baseDir, "enlace.txt")).Trim();
            if (l != "" && Path.IsPathRooted(l) && Directory.Exists(l)) root = l;
        }
        catch { }
        string prof = Path.Combine(root, "profiles", "default");
        string pe = Path.Combine(prof, "npm-global", "node_modules", "@anthropic-ai", "claude-code", "bin", "claude.exe");
        shared = File.Exists(pe);
        engine = shared ? pe : Path.Combine(dataDir, "engine", "claude.exe");
        configDir = shared ? Path.Combine(prof, "claude-config") : Path.Combine(dataDir, "config");
        Directory.CreateDirectory(configDir);
        string gb = Path.Combine(root, "app", "bash", "bin", "bash.exe");
        gitBash = File.Exists(gb) ? gb : null;
        string gd = Path.Combine(root, "app", "git", "cmd");
        gitDir = File.Exists(Path.Combine(gd, "git.exe")) ? gd : null;
        try { pack = UnpackSkills(); } catch { pack = null; }
    }

    // Skills incluidas: van en el exe y se cargan como plugin de sesion, sin tocar la configuracion de Claude Code.
    string UnpackSkills()
    {
        string dir = Path.Combine(dataDir, "skills", "portable");
        WriteIfChanged(Path.Combine(dir, ".claude-plugin", "plugin.json"), Program.Resource("plugin.json"));
        foreach (string r in Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.StartsWith("skill.")))
            WriteIfChanged(Path.Combine(dir, "skills", r.Substring(6), "SKILL.md"), Program.Resource(r));
        return dir;
    }

    static void WriteIfChanged(string file, byte[] want)
    {
        if (File.Exists(file) && File.ReadAllBytes(file).SequenceEqual(want)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllBytes(file, want);
    }

    async void OnLoad(object sender, EventArgs e)
    {
        try
        {
            FindPaths();
            string lib = Path.Combine(dataDir, "lib");
            Directory.CreateDirectory(lib);
            string loader = Path.Combine(lib, "WebView2Loader.dll");
            byte[] want = Program.Resource("WebView2Loader.dll");
            if (!File.Exists(loader) || !File.ReadAllBytes(loader).SequenceEqual(want)) File.WriteAllBytes(loader, want);
            CoreWebView2Environment.SetLoaderDllFolderPath(lib);
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(dataDir, "webview"));
            await web.EnsureCoreWebView2Async(env);
            var st = web.CoreWebView2.Settings;
            st.AreDevToolsEnabled = false;
            st.IsStatusBarEnabled = false;
            st.AreBrowserAcceleratorKeysEnabled = false;
            bool first = true;
            web.CoreWebView2.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs a)
            {
                if (first) { first = false; return; }
                a.Cancel = true;
                OpenUrl(a.Uri);
            };
            web.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs a)
            {
                a.Handled = true;
                OpenUrl(a.Uri);
            };
            web.CoreWebView2.WebMessageReceived += OnMessage;
            string html = Encoding.UTF8.GetString(Program.Resource("ui.html")).Replace("__NONCE__", Guid.NewGuid().ToString("N"));
            web.CoreWebView2.NavigateToString(html);
        }
        catch (Exception ex)
        {
            MessageBox.Show("The window could not be started.\n\n" + ex.Message +
                "\n\nMicrosoft Edge WebView2 Runtime is required (included in Windows 11).", "PocketDesk",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    static void OpenUrl(string u)
    {
        Uri x;
        if (Uri.TryCreate(u, UriKind.Absolute, out x) && (x.Scheme == "https" || x.Scheme == "http"))
            try { Process.Start(x.AbsoluteUri); } catch { }
    }

    // ---------- puente con la interfaz ----------
    void Ui(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(a); } catch (InvalidOperationException) { }
    }

    void PostRaw(string s) { Ui(delegate { if (web.CoreWebView2 != null) web.CoreWebView2.PostWebMessageAsJson(s); }); }
    void Post(string type, object data) { PostRaw("{\"t\":\"" + type + "\",\"d\":" + json.Serialize(data) + "}"); }

    static string Str(IDictionary<string, object> d, string k)
    {
        object v;
        return d.TryGetValue(k, out v) && v != null ? v.ToString() : null;
    }

    void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var m = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
            switch (Str(m, "c"))
            {
                case "hello": SendState(); break;
                case "start": StartEngine(m); break;
                case "send": Send(Str(m, "line")); break;
                case "save": File.WriteAllText(Path.Combine(dataDir, "settings.json"), json.Serialize(m["settings"])); break;
                case "open": OpenUrl(Str(m, "url")); break;
                case "folder": PickFolder(Str(m, "cwd"), Str(m, "title")); break;
                case "files": PickFiles(Str(m, "cwd"), Str(m, "title")); break;
                case "drop": DropFiles(e.AdditionalObjects); break;
                case "branch": Post("branch", Branch(Str(m, "cwd"))); break;
                case "auth": Auth(Str(m, "how")); break;
                case "download": Download(); break;
                case "sessions": Background(ListSessions); break;
                case "plugins": { string pc = Str(m, "cwd"); Background(delegate { ListPlugins(pc); }); break; }
                case "pluginDo": Background(delegate { PluginDo(m); }); break;
                case "session": { string id = Str(m, "id"); Background(delegate { LoadSession(id); }); break; }
            }
        }
        catch (Exception ex) { Post("error", ex.Message); }
    }

    void Background(Action a)
    {
        ThreadPool.QueueUserWorkItem(delegate { try { a(); } catch (Exception ex) { Post("error", ex.Message); } });
    }

    void SendState()
    {
        object settings = null;
        try { settings = json.DeserializeObject(File.ReadAllText(Path.Combine(dataDir, "settings.json"))); } catch { }
        string ws = Path.Combine(dataDir, "workspace");
        Directory.CreateDirectory(ws);
        Post("state", new { engine = File.Exists(engine), shared = shared, workspace = ws, settings = settings, data = dataDir });
    }

    // Los textos visibles se traducen en ui.html: los titulos llegan en el mensaje y los errores salen como "@clave detalle".
    void PickFolder(string cwd, string title)
    {
        using (var d = new FolderBrowserDialog { Description = title ?? "", SelectedPath = cwd ?? "" })
            if (d.ShowDialog(this) == DialogResult.OK) Post("folder", d.SelectedPath);
    }

    void PickFiles(string cwd, string title)
    {
        using (var d = new OpenFileDialog { Multiselect = true, InitialDirectory = cwd, Title = title ?? "" })
            if (d.ShowDialog(this) == DialogResult.OK) Post("files", d.FileNames);
    }

    void DropFiles(IReadOnlyList<object> dropped)
    {
        var paths = dropped.OfType<CoreWebView2File>().Select(f => f.Path).Where(p => !string.IsNullOrEmpty(p)).ToArray();
        if (paths.Length > 0) Post("files", paths);
        if (paths.Length < dropped.Count) Post("error", "@xDrop");
    }

    static string Branch(string cwd)
    {
        try
        {
            for (var d = new DirectoryInfo(cwd); d != null; d = d.Parent)
            {
                string git = Path.Combine(d.FullName, ".git");
                if (File.Exists(git)) git = Path.Combine(d.FullName, File.ReadAllText(git).Replace("gitdir:", "").Trim());  // worktree o submodulo
                else if (!Directory.Exists(git)) continue;
                string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
                return head.StartsWith("ref: refs/heads/") ? head.Substring(16) : head.Substring(0, 7);
            }
        }
        catch { }
        return null;
    }

    // ---------- motor ----------
    ProcessStartInfo Psi(string args, string cwd)
    {
        var p = new ProcessStartInfo(engine, args) { UseShellExecute = false, WorkingDirectory = cwd };
        foreach (string k in p.EnvironmentVariables.Keys.Cast<string>().ToList())
            if (k.StartsWith("CLAUDE_", StringComparison.OrdinalIgnoreCase) || k.Equals("CLAUDECODE", StringComparison.OrdinalIgnoreCase))
                p.EnvironmentVariables.Remove(k);
        p.EnvironmentVariables["CLAUDE_CONFIG_DIR"] = configDir;
        p.EnvironmentVariables["DISABLE_AUTOUPDATER"] = "1";
        if (gitBash != null) p.EnvironmentVariables["CLAUDE_CODE_GIT_BASH_PATH"] = gitBash;
        if (gitDir != null) p.EnvironmentVariables["PATH"] = p.EnvironmentVariables["PATH"] + ";" + gitDir;
        return p;
    }

    // Solo identificadores simples llegan a la linea de comandos.
    static string Arg(string flag, string v)
    {
        if (string.IsNullOrEmpty(v)) return "";
        foreach (char c in v) if (!char.IsLetterOrDigit(c) && "-_.[]:/@".IndexOf(c) < 0) throw new ArgumentException("@xValue " + v);
        return " " + flag + " " + v;
    }

    void StartEngine(Dictionary<string, object> m)
    {
        StopEngine();
        if (!File.Exists(engine)) { SendState(); return; }
        string cwd = Str(m, "cwd");
        if (string.IsNullOrEmpty(cwd) || !Directory.Exists(cwd)) cwd = Path.Combine(dataDir, "workspace");
        string args = "-p --input-format stream-json --output-format stream-json --verbose --include-partial-messages --replay-user-messages --permission-prompt-tool stdio"
            + (pack == null ? "" : " --plugin-dir \"" + pack + "\"")
            + Arg("--model", Str(m, "model")) + Arg("--effort", Str(m, "effort")) + Arg("--permission-mode", Str(m, "mode")) + Arg("--resume", Str(m, "resume"));
        var psi = Psi(args, cwd);
        psi.CreateNoWindow = true;
        psi.RedirectStandardInput = psi.RedirectStandardOutput = psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = psi.StandardErrorEncoding = new UTF8Encoding(false);
        int gen = ++generation;
        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var err = new StringBuilder();
        p.OutputDataReceived += delegate(object s, DataReceivedEventArgs a)
        {
            if (a.Data != null && a.Data.StartsWith("{") && gen == generation) PostRaw("{\"t\":\"engine\",\"d\":" + a.Data + "}");
        };
        p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs a)
        {
            if (a.Data != null) lock (err) if (err.Length < 4000) err.AppendLine(a.Data);
        };
        p.Exited += delegate
        {
            if (gen != generation) return;
            string t; lock (err) t = err.ToString();
            Post("exit", t);
        };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        proc = p;
        Post("started", cwd);
        Post("branch", Branch(cwd));
    }

    void Send(string line)
    {
        if (proc == null || proc.HasExited || line == null) { Post("exit", ""); return; }
        byte[] b = Encoding.UTF8.GetBytes(line.Replace("\n", " ") + "\n");
        proc.StandardInput.BaseStream.Write(b, 0, b.Length);
        proc.StandardInput.BaseStream.Flush();
    }

    void StopEngine()
    {
        generation++;
        Process p = proc;
        proc = null;
        if (p == null) return;
        try
        {
            if (p.HasExited) return;
            p.StandardInput.Close();              // cierre limpio: guarda la conversacion
            if (p.WaitForExit(1200)) return;
            var k = new ProcessStartInfo("taskkill.exe", "/T /F /PID " + p.Id) { CreateNoWindow = true, UseShellExecute = false };
            using (var t = Process.Start(k)) t.WaitForExit(3000);
        }
        catch { }
    }

    // ---------- plugins ----------
    // Ejecuta "claude plugin ..." sin ventana y devuelve su salida.
    string Cli(string args, string cwd, int seconds, out bool ok)
    {
        var psi = Psi("plugin " + args, !string.IsNullOrEmpty(cwd) && Directory.Exists(cwd) ? cwd : dataDir);
        psi.CreateNoWindow = true;
        psi.RedirectStandardInput = psi.RedirectStandardOutput = psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = psi.StandardErrorEncoding = new UTF8Encoding(false);
        psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";    // nunca esperar una contrasena que nadie ve
        psi.EnvironmentVariables["GCM_INTERACTIVE"] = "never";
        using (var p = Process.Start(psi))
        {
            p.StandardInput.Close();
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(seconds * 1000))
            {
                var k = new ProcessStartInfo("taskkill.exe", "/T /F /PID " + p.Id) { CreateNoWindow = true, UseShellExecute = false };
                using (var t = Process.Start(k)) t.WaitForExit(3000);
                throw new TimeoutException("@xTime");
            }
            ok = p.ExitCode == 0;
            return ok || o.Result.Trim() != "" ? o.Result : e.Result;
        }
    }

    static IEnumerable<Dictionary<string, object>> Items(object list)
    {
        var l = list as IEnumerable;
        return l == null ? new Dictionary<string, object>[0] : l.OfType<Dictionary<string, object>>();
    }

    static string Origin(object source)
    {
        var d = source as Dictionary<string, object>;
        if (d == null) return "";                                 // carpeta del propio catalogo
        if (Str(d, "source") == "command") return "command";
        return Str(d, "url") ?? Str(d, "repo") ?? Str(d, "package") ?? Str(d, "source") ?? "";
    }

    static object Get(IDictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v : null; }

    bool HasGit()
    {
        return gitDir != null || (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Any(delegate(string d)
        {
            try { return d.Trim() != "" && File.Exists(Path.Combine(d.Trim().Trim('"'), "git.exe")); } catch { return false; }
        });
    }

    void ListPlugins(string cwd)
    {
        try
        {
            lock (pluginLock)
            {
                bool ok;
                string s = Cli("list --json --available", cwd, 60, out ok);
                if (!ok) throw new InvalidOperationException(s.Trim());
                var all = json.Deserialize<Dictionary<string, object>>(s);
                string ms = Cli("marketplace list --json", cwd, 60, out ok);
                if (!ok) throw new InvalidOperationException(ms.Trim());
                Post("plugins", new
                {
                    git = HasGit(),
                    installed = Items(Get(all, "installed")).Where(p => !(Str(p, "id") ?? "").EndsWith("@builtin"))
                        .Select(p => new { id = Str(p, "id"), version = Str(p, "version"), scope = Str(p, "scope"), on = Str(p, "enabled") == "True" }).ToList(),
                    available = Items(Get(all, "available"))
                        .Select(p => new { id = Str(p, "pluginId"), name = Str(p, "name"), desc = Str(p, "description") ?? "", market = Str(p, "marketplaceName"), from = Origin(Get(p, "source")), n = Get(p, "installCount") ?? 0 }).ToList(),
                    markets = Items(json.DeserializeObject(ms)).Select(p => new { name = Str(p, "name"), from = Str(p, "repo") ?? Str(p, "url") ?? Str(p, "path") ?? "" }).ToList()
                });
            }
        }
        catch (Exception ex) { Post("pluginsError", ex.Message); }
    }

    const string Id = @"[A-Za-z0-9][A-Za-z0-9_.\-]*";
    static string Check(string v, string pattern)
    {
        if (v == null || !Regex.IsMatch(v, @"\A(?:" + pattern + @")\z")) throw new ArgumentException("@xValue " + v);
        return v;
    }

    void PluginDo(Dictionary<string, object> m)
    {
        string what = Str(m, "what"), id = Str(m, "id"), cwd = Str(m, "cwd"), msg = "";
        bool ok = false;
        try
        {
            string args;
            switch (what)
            {
                case "install": args = "install " + Check(id, Id + "@" + Id) + " --json"; break;   // sin -y: no se aceptan comandos del catalogo
                case "uninstall": case "enable": case "disable":
                    args = what + " " + Check(id, Id + "@" + Id) + " --json --scope " + Check(Str(m, "scope") ?? "user", "user|project|local"); break;
                case "marketAdd":
                    args = "marketplace add " + Check(id, Id + "/" + Id + @"|https://[A-Za-z0-9][A-Za-z0-9.\-]*(:[0-9]+)?/[A-Za-z0-9_.~/\-]+") + " --json"; break;
                case "marketUpdate": args = "marketplace update " + Check(id, Id) + " --json"; break;
                case "marketRemove": args = "marketplace remove " + Check(id, Id) + " --json"; break;
                default: throw new ArgumentException("@xValue " + what);
            }
            lock (pluginLock) msg = Cli(args, cwd, 240, out ok).Trim();
            string line = msg.Split('\n').LastOrDefault(l => l.StartsWith("{"));
            if (line != null) try { msg = Str(json.Deserialize<Dictionary<string, object>>(line), "message") ?? msg; } catch { }
        }
        catch (Exception ex) { ok = false; msg = ex.Message; }
        Post("pluginDone", new { what = what, id = id, ok = ok, msg = msg.Length > 600 ? msg.Substring(0, 600) : msg });
        ListPlugins(cwd);
    }

    void Auth(string how)
    {
        string a = how == "logout" ? "auth logout" : "auth login --console";
        var psi = Psi(a, dataDir);                // consola visible: permite pegar el codigo si el navegador no vuelve solo
        psi.CreateNoWindow = how == "logout";
        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.Exited += delegate { Post("auth", how); };
        p.Start();
    }

    // ---------- descarga del motor oficial ----------
    static HttpWebResponse Get(string url)
    {
        var r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = "PocketDesk";
        r.Timeout = r.ReadWriteTimeout = 60000;
        if (r.Proxy != null) r.Proxy.Credentials = CredentialCache.DefaultNetworkCredentials;
        return (HttpWebResponse)r.GetResponse();
    }

    void Download()
    {
        if (busyDownload || shared) return;
        busyDownload = true;
        StopEngine();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string dir = Path.GetDirectoryName(engine), tgz = Path.Combine(dir, "download.tgz"), tmp = engine + ".new";
            try
            {
                Directory.CreateDirectory(dir);
                IDictionary<string, object> dist;
                using (var r = Get(Registry + "latest"))
                using (var sr = new StreamReader(r.GetResponseStream()))
                    dist = (IDictionary<string, object>)json.Deserialize<Dictionary<string, object>>(sr.ReadToEnd())["dist"];
                string url = Str(dist, "tarball"), integrity = Str(dist, "integrity");
                if (url == null || !url.StartsWith("https://registry.npmjs.org/") || integrity == null || !integrity.StartsWith("sha512-"))
                    throw new InvalidDataException("@xServer");
                using (var sha = SHA512.Create())
                {
                    using (var r = Get(url))
                    using (var i = r.GetResponseStream())
                    using (var o = File.Create(tgz))
                    {
                        byte[] b = new byte[1 << 17];
                        long done = 0, total = r.ContentLength; int n, last = -1;
                        while ((n = i.Read(b, 0, b.Length)) > 0)
                        {
                            o.Write(b, 0, n);
                            sha.TransformBlock(b, 0, n, null, 0);
                            done += n;
                            int pc = total > 0 ? (int)(done * 100 / total) : 0;
                            if (pc != last) { last = pc; Post("progress", pc); }
                        }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    if ("sha512-" + Convert.ToBase64String(sha.Hash) != integrity) throw new InvalidDataException("@xHash");
                }
                Post("progress", 100);
                Untar(tgz, "claude.exe", tmp);
                if (File.Exists(engine)) File.Delete(engine);
                File.Move(tmp, engine);
                Ui(SendState);
            }
            catch (Exception ex) { Post("downloadError", ex.Message); }
            finally
            {
                try { File.Delete(tgz); File.Delete(tmp); } catch { }
                busyDownload = false;
            }
        });
    }

    static void ReadFull(Stream s, byte[] b, int n)
    {
        for (int o = 0; o < n; ) { int r = s.Read(b, o, n - o); if (r <= 0) throw new EndOfStreamException(); o += r; }
    }

    static void Untar(string tgz, string wanted, string dest)
    {
        using (var gz = new GZipStream(File.OpenRead(tgz), CompressionMode.Decompress))
        {
            byte[] h = new byte[512], b = new byte[1 << 17];
            while (true)
            {
                ReadFull(gz, h, 512);
                if (h[0] == 0) break;
                string name = Encoding.ASCII.GetString(h, 0, 100).TrimEnd('\0');
                long size = Convert.ToInt64(Encoding.ASCII.GetString(h, 124, 12).Trim('\0', ' '), 8);
                bool hit = Path.GetFileName(name) == wanted;
                using (Stream o = hit ? (Stream)File.Create(dest) : Stream.Null)
                    for (long left = size; left > 0; ) { int n = (int)Math.Min(left, b.Length); ReadFull(gz, b, n); o.Write(b, 0, n); left -= n; }
                if (hit) return;
                int pad = (int)((512 - size % 512) % 512);
                if (pad > 0) ReadFull(gz, h, pad);
            }
        }
        throw new InvalidDataException("@xPack " + wanted);
    }

    // ---------- historial ----------
    static IEnumerable<string> Lines(string file)
    {
        using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var r = new StreamReader(fs, Encoding.UTF8)) { string l; while ((l = r.ReadLine()) != null) yield return l; }
    }

    IEnumerable<FileInfo> SessionFiles()
    {
        string root = Path.Combine(configDir, "projects");
        if (!Directory.Exists(root)) return new FileInfo[0];
        return Directory.GetDirectories(root).SelectMany(d => new DirectoryInfo(d).GetFiles("*.jsonl")).OrderByDescending(f => f.LastWriteTimeUtc);
    }

    static string UserText(Dictionary<string, object> o)
    {
        if (Str(o, "type") != "user" || Str(o, "isMeta") == "True" || !o.ContainsKey("message")) return null;
        var msg = o["message"] as Dictionary<string, object>;
        if (msg == null || !msg.ContainsKey("content")) return null;
        string s = msg["content"] as string;
        var arr = msg["content"] as IEnumerable;
        if (s == null && arr != null)
            foreach (object x in arr) { var b = x as Dictionary<string, object>; if (b != null && Str(b, "type") == "text") { s = Str(b, "text"); break; } }
        if (s != null && s.StartsWith("<command-"))               // conversacion iniciada con una skill
        {
            Match n = Regex.Match(s, "<command-name>([^<]*)</command-name>"), a = Regex.Match(s, "<command-args>(.*?)</command-args>", RegexOptions.Singleline);
            s = n.Success ? n.Groups[1].Value + " " + a.Groups[1].Value : null;
        }
        return string.IsNullOrWhiteSpace(s) || s.StartsWith("<") ? null : s.Trim();
    }

    void ListSessions()
    {
        var list = new List<object>();
        foreach (var f in SessionFiles().Take(60))
        {
            try
            {
                foreach (string l in Lines(f.FullName).Take(80))
                {
                    if (l.IndexOf("\"type\":\"user\"", StringComparison.Ordinal) < 0) continue;
                    var o = json.Deserialize<Dictionary<string, object>>(l);
                    string t = UserText(o);
                    if (t == null) continue;
                    list.Add(new { id = Path.GetFileNameWithoutExtension(f.Name), title = t.Length > 90 ? t.Substring(0, 90) : t, cwd = Str(o, "cwd"), time = f.LastWriteTimeUtc.ToString("o") });
                    break;
                }
            }
            catch { }
            if (list.Count >= 40) break;
        }
        Post("sessions", list);
    }

    void LoadSession(string id)
    {
        Guid g;
        if (!Guid.TryParse(id, out g)) return;
        var f = SessionFiles().FirstOrDefault(x => Path.GetFileNameWithoutExtension(x.Name) == id);
        if (f == null) throw new FileNotFoundException("@xSession");
        var q = new Queue<string>();
        foreach (string l in Lines(f.FullName))
        {
            if (!l.StartsWith("{") || !l.EndsWith("}") || (l.IndexOf("\"type\":\"user\"") < 0 && l.IndexOf("\"type\":\"assistant\"") < 0 && l.IndexOf("\"type\":\"queued_command\"") < 0)) continue;
            q.Enqueue(l);
            if (q.Count > 400) q.Dequeue();
        }
        PostRaw("{\"t\":\"session\",\"d\":{\"id\":\"" + id + "\",\"items\":[" + string.Join(",", q) + "]}}");
    }
}
