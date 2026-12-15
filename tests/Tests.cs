using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;

namespace BitWeb
{
    internal static class Tests
    {
        private const string Token="0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        private const string PW="Test!<p@ss>&\"";
        private static int passed;
        static void Expect(bool ok, string name)
        {
            if(!ok) throw new InvalidOperationException("Failed: "+name);
            passed++;
        }

        // Capture only the synthetic form over loopback with the same .NET HTTP stack.
        static string RoundTrip(string path)
        {
            TcpListener test = new TcpListener(IPAddress.Loopback,0);
            test.Start();
            try
            {
                var read=Task.Run(delegate {
                    using(var client=test.AcceptTcpClient())
                    using(var stream=client.GetStream())
                    using(var reader=new StreamReader(stream,Encoding.ASCII))
                    {
                        stream.ReadTimeout=4000;
                        string line=reader.ReadLine();
                        while(!String.IsNullOrEmpty(reader.ReadLine())) {}
                        byte[] ok=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        stream.Write(ok,0,ok.Length);
                        return line.Split(' ')[1];
                    }
                });
                var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+((IPEndPoint)test.LocalEndpoint).Port+path);
                request.Proxy=null;
                request.KeepAlive=false;
                request.AllowAutoRedirect=false;
                request.Timeout=5000;
                request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using(var response=request.GetResponse()) {}
                return read.Result;
            }
            finally { test.Stop(); }
        }

        private sealed class Fake : IPortal
        {
            public bool onCampus=true, internet=false, accept=true, permitted=true, lost=false, missing=false, becameOnline=false;
            public string state="offline", ac="43", token=Token;
            public int attempts, marks, loads, reads;
            public bool Current(){return onCampus && !(lost && loads>0);}
            public bool Internet(){return internet;}
            public string State(){reads++;return becameOnline && reads>1 ? "online" : state;}
            public string Controller(){return ac;}
            public string Challenge(string user){return token;}
            public Result Submit(string data)
            {
                Expect(marks==1 && !data.Contains(PW) && data.Contains("action=login"),"submit");
                attempts++; return accept?Result.Sent:Result.Rejected;
            }
            public string Ip { get { return "192.0.2.55"; } }
            public Result Run()
            {
                return Login.Run(this,delegate{return permitted;},delegate {
                    loads++;
                    return missing?null:new [] {"demo",PW};
                },delegate { marks++; });
            }
        }

        private static void Preview()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var form = new Settings())
            {
                form.CreateControl();
                using (var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                {
                    using (var g = Graphics.FromImage(bitmap)) g.Clear(Color.White);
                    foreach (Control c in form.Controls)
                    {
                        if (c is Button && c.Text != "保存并启用") continue;
                        c.CreateControl();
                        c.DrawToBitmap(bitmap,c.Bounds);
                    }
                    bitmap.Save("assets/settings.png",System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }

        private static void SettingsLifecycle()
        {
            Expect(!AppControl.Enabled && !Storage.HasLogin, "empty user directory");
            Expect(!Storage.IsAccount("") && !Storage.IsAccount("not-a-student")
                   && !Storage.IsAccount("0000000000000000000"),"invalid student ID");
            bool invalid=false;
            try { AppControl.Enable("0000000000",""); } catch(ArgumentException) { invalid=true; }
            Expect(invalid && !File.Exists(Storage.Exe),"reject before installation");
            AppControl.Enable("0000000000","Example-Key-1234-Abc");
            Expect(AppControl.Enabled && File.Exists(Startup.SettingsPath),"installed and enabled");
            Expect(Storage.Load()[0]=="0000000000" && Storage.Load()[1]=="Example-Key-1234-Abc","DPAPI round trip");
            using (var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Storage.Exe, "--verify-demo") {
                UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=Storage.Dir
            }))
                Expect(child.WaitForExit(10000) && child.ExitCode==0,"fresh process reads same-user saved data");
            var bytes=File.ReadAllBytes(Storage.Login);
            Expect(!Encoding.UTF8.GetString(bytes).Contains("Example-Key-1234-Abc"),"protected data");
            Expect(!File.ReadAllText(Storage.LogFile).Contains("0000000000") && !File.ReadAllText(Storage.LogFile).Contains("Example-Key-1234-Abc"),"log privacy");
            File.WriteAllText(Storage.Pause,"review");
            File.WriteAllText(Storage.LastTry,"pending");
            AppControl.Enable("0000000000","Second-Demo-Key");
            Expect(!File.Exists(Storage.Pause) && !File.Exists(Storage.LastTry),"clear pause on new save");
            Expect(Storage.Load()[1]=="Second-Demo-Key" && Startup.Kind()=="startup","password update");
            AppControl.Disable();
            Expect(!AppControl.Enabled && !Storage.HasLogin && !File.Exists(Startup.LinkPath),"disabled");
            Expect(File.Exists(Startup.SettingsPath),"start menu remains available");
            File.WriteAllText(Startup.LinkPath,"foreign");
            Startup.Disable();
            Expect(File.ReadAllText(Startup.LinkPath)=="foreign","preserve unrelated shortcut");
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if(args.Length==1 && args[0]=="--verify-demo")
            {
                var dir=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                if(dir.Parent==null || !dir.Parent.Name.StartsWith("BitWeb-Test-")) return 2;
                var demo=Storage.Decrypt(File.ReadAllBytes(Path.Combine(dir.FullName,"login.dpapi")));
                return demo[0]=="0000000000" && demo[1]=="Example-Key-1234-Abc" ? 0 : 3;
            }
            try
            {
                if(args.Length==1 && args[0]=="--preview") Preview();
                SettingsLifecycle();
                // Compared with the official BIT page locally using a fixed, fictional
                // challenge. No live account, cookie or portal is used by this test.
                string q=Uri.UnescapeDataString(Srun.Parameters("demo",PW,"192.0.2.55","43",Token));
                Expect(q.Contains("&password={MD5}b62fd8a8bb1552737433f3b2d4e9dc4a&"),"HMAC");
                Expect(q.Contains("&info={SRBX1}Bwrd94AUt5SP9JPlYGc93Pd/kzxeBSlOK30Vv/Pvw0GT0fImOEv4EFiqFh+9lWrvOjWJGFHdCeBhC4XNbBPyEy9Z/XpajVDZYTZoiW239JfFdtnZfTqlOMq1AwObQ5n56C7sXE5KF+9=&"),"SRBX1");
                Expect(q.Contains("&chksum=754829bbe6adc03df26db31e814107c798b5b110&"),"checksum");
                Expect(!q.Contains(PW),"no plain password");
                // Exact URL-encoded form produced by BIT's JS, including optional fields.
                string full=Srun.Parameters("0000000000","Example-Key-1234-Abc","192.0.2.55","43",Token);
                string path="/cgi-bin/srun_portal?callback=bitCheck"+full+"&_=1797171234567";
                Expect(RoundTrip(path)==path,"real .NET HTTP encoding");
                Expect(full=="&action=login&username=0000000000&password=%7BMD5%7Dcf9c3cf4e06fc130dce98960f550f007&ac_id=43&ip=192.0.2.55&chksum=559a586144d2e099d9ccbf8435af080f8fc464bf&info=%7BSRBX1%7DsqboneJci1UhxlxnURzn%2BouO1pan4ljW%2BmH%2FI1%2BqTDCvFaDstGH8yhakh2AdcP0kdWo%2B%2BuUEvZGL%2BazennQLh5Sz1PK%2BT2sb77y52zXQb%2BGsL5fovipf1hvJ7TcNoYG%2FjkpyjTlkaxqe6BI%2BY11EQj1Lf1Z%3D&n=200&type=1&os=Windows+10&name=Windows&double_stack=0&ignore=2&cas_account=&cas_password=","complete wire form");
                string label;
                Expect(Gateway.Classify(Portal.Parse("{\"error\":\"ok\"}"),out label)==Result.Sent,"ok reply");
                Expect(Gateway.Classify(Portal.Parse("{\"error\":\"login_error\",\"ecode\":\"E2901\"}"),out label)==Result.Rejected && label=="E2901","reject");
                Expect(Gateway.Classify(Portal.Parse("{\"error\":\"login_error\",\"error_msg\":\"E2532: wait\"}"),out label)==Result.Temporary,"too soon");
                Expect(Gateway.Classify(Portal.Parse("{\"error\":\"challenge_expire_error\"}"),out label)==Result.Temporary,"expired");
                Expect(Gateway.Classify(Portal.Parse("{\"error\":\"verify_code_error\"}"),out label)==Result.Manual,"captcha");
                Expect(Gateway.Classify(Portal.Parse("{\"error\":\"login_error\",\"ecode\":\"E2621\"}"),out label)==Result.Manual,"device limit");
                Expect(Gateway.Classify(Portal.Parse("{\"error\":\"arbitrary personal data\"}"),out label)==Result.Unconfirmed && !label.Contains("personal"),"unknown, redacted");
                Expect(Gateway.Classify(Portal.Parse("{}"),out label)==Result.Unconfirmed,"no permanent lock on unknown reply");
                Expect(Portal.DiscoverFrom("http://10.0.0.55/srun_portal_pc?ac_id=43&theme=bit","")=="43","redirect");
                Expect(Portal.DiscoverFrom(null,"<script>location='http://10.0.0.55/index_1.html?a=x&amp;ac_id=88';</script>")=="88","script redirect");
                foreach(string bad in new [] {"http://10.0.0.55.invalid/?ac_id=1","http://10.0.0.55@host.invalid/?ac_id=1","http://10.0.0.55:8080/?ac_id=2","http://10.0.0.55/?ac_id=invalid","http://10.0.0.55/other?ac_id=42"})
                    Expect(Portal.DiscoverFrom(bad,"")==null,"foreign/malformed URL");
                Expect(Portal.Field(Portal.Parse("bitCheck({\"error\":\"not_online_error\"});"),"error")=="not_online_error","offline reply");
                bool refused=false;
                try{Portal.Parse("doSomething({})");}catch(InvalidDataException){refused=true;}
                Expect(refused,"invalid JSONP");
                var a=new Fake {onCampus=false};
                Expect(a.Run()==Result.Outside && a.loads==0 && a.attempts==0,"other wifi");
                a=new Fake {internet=true};
                Expect(a.Run()==Result.Connected && a.loads==0 && a.attempts==0 && a.reads==0,"online");
                a=new Fake {state="online"};
                Expect(a.Run()==Result.OnlineNoInternet && a.loads==0 && a.attempts==0,"partial outage");
                a=new Fake {state="unknown"};
                Expect(a.Run()==Result.Retry && a.loads==0 && a.attempts==0,"unknown");
                a=new Fake {ac=null};
                Expect(a.Run()==Result.Retry && a.loads==0 && a.attempts==0,"malformed portal");
                a=new Fake {permitted=false};
                Expect(a.Run()==Result.Paused && a.loads==0 && a.attempts==0,"paused");
                a=new Fake {missing=true};
                Expect(a.Run()==Result.Missing && a.attempts==0,"no credentials");
                a=new Fake {token=null};
                Expect(a.Run()==Result.Retry && a.attempts==0,"missing challenge");
                a=new Fake {becameOnline=true};
                Expect(a.Run()==Result.OnlineNoInternet && a.attempts==0,"parallel login");
                a=new Fake {lost=true};
                Expect(a.Run()==Result.Outside && a.attempts==0,"network changed");
                a=new Fake();
                Expect(a.Run()==Result.Sent && a.marks==1 && a.attempts==1,"offline login");
                a=new Fake {accept=false};
                Expect(a.Run()==Result.Rejected && a.attempts==1,"server rejection");
                Console.WriteLine("Offline checks passed: "+passed);
                return 0;
            }
            catch(Exception e)
            {
                // Fixtures only. Show failing method names even without PDB files on CI.
                Console.Error.WriteLine("Failure after {0} checks: {1} (0x{2:X8})",passed,e.GetType().Name,e.HResult);
                Console.Error.WriteLine(e.StackTrace);
                return 1;
            }
            finally
            {
                string root=Path.GetFullPath(AppPaths.TestRoot);
                if(Directory.Exists(root) && String.Equals(Path.GetDirectoryName(root),Path.GetTempPath().TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)
                    && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(root),@"^BitWeb-Test-[a-f0-9]{32}$"))
                    Directory.Delete(root,true);
            }
        }
    }
}
