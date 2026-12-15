using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace BitWeb
{
    internal sealed class Portal
    {
        internal const string Host = "10.0.0.55";
        internal const string Root = "http://" + Host;
        internal readonly string Address;
        private readonly CookieContainer session = new CookieContainer();
        private string loginPage;
        internal Portal(string address) { Address = address; }

        internal bool Current()
        {
            return Address != null && Address == CampusNetwork.GetAddress() && CampusNetwork.MatchesRoute(Address, Host);
        }

        private sealed class Reply
        {
            internal string Location, Body;
            internal int Code;
        }

        private Reply Read(string url, bool statusOnly)
        {
            if (!Current()) throw new InvalidOperationException();
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Proxy = null;
            req.AllowAutoRedirect = false;
            req.UseDefaultCredentials = false;
            req.KeepAlive = false;
            req.Timeout = statusOnly ? 4000 : 5500;
            req.ReadWriteTimeout = 4000;
            req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) BITWebAuto/1.0";
            if (req.RequestUri.Host == Host)
            {
                req.CookieContainer = session;
                if (loginPage != null && req.RequestUri.AbsolutePath.StartsWith("/cgi-bin/", StringComparison.Ordinal))
                {
                    req.Referer = loginPage;
                    req.Headers["X-Requested-With"] = "XMLHttpRequest";
                    req.Accept = "text/javascript, application/javascript, application/ecmascript, application/x-ecmascript, */*; q=0.01";
                }
            }
            req.ServicePoint.BindIPEndPointDelegate = delegate(ServicePoint p, IPEndPoint remote, int retries) {
                if (retries > 0 || remote.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                    throw new WebException();
                return new IPEndPoint(IPAddress.Parse(Address), 0);
            };
            using (var res = (HttpWebResponse)req.GetResponse())
            {
                var reply = new Reply { Code = (int)res.StatusCode, Location = res.Headers["Location"], Body = "" };
                if (statusOnly || reply.Code != 200) return reply;
                using (StreamReader reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                {
                    char[] buf = new char[4096];
                    StringBuilder s = new StringBuilder();
                    int count;
                    while ((count = reader.Read(buf,0,buf.Length)) > 0)
                    {
                        s.Append(buf,0,count);
                        if(s.Length > 196608) throw new InvalidDataException();
                    }
                    reply.Body = s.ToString();
                }
                return reply;
            }
        }

        internal bool Internet()
        {
            foreach(string url in new [] { "https://www.baidu.com/robots.txt", "https://www.microsoft.com/favicon.ico" })
            {
                try { if(Read(url, true).Code == 200) return true; }
                catch (WebException) { }
                catch (IOException) { }
            }
            return false;
        }

        internal static string Field(Dictionary<string,object> response, string name)
        {
            object v;
            return response.TryGetValue(name, out v) && v is string ? (string)v : "";
        }

        internal static Dictionary<string,object> Parse(string text)
        {
            text = text.Trim().TrimEnd(';');
            if (text.StartsWith("bitCheck(", StringComparison.Ordinal) && text.EndsWith(")", StringComparison.Ordinal))
                text = text.Substring(9, text.Length - 10);
            if (!text.StartsWith("{") || text.Length > 32768) throw new InvalidDataException();
            var obj = new JavaScriptSerializer { MaxJsonLength = 32768, RecursionLimit = 8 }.DeserializeObject(text);
            var map = obj as Dictionary<string,object>;
            if (map == null) throw new InvalidDataException();
            return map;
        }

        internal Dictionary<string,object> Request(string path, string query)
        {
            Reply r = Read(Root + "/cgi-bin/" + path + "?callback=bitCheck" + query +
                           "&_=" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),false);
            if (r.Code != 200) throw new InvalidDataException();
            return Parse(r.Body);
        }

        internal string State(out string id)
        {
            id = "";
            var state = Request("rad_user_info", "");
            var code = Field(state, "error");
            if (code == "ok" && Field(state,"online_ip")==Address)
            {
                var name = Field(state,"user_name");
                if (Storage.IsAccount(name)) id = name;
                return "online";
            }
            if (code == "not_online_error" || code == "not_online" || code == "ip_not_online_error") return "offline";
            return "unknown";
        }

        // HTTP discovery is untrusted. Never forward an arbitrary redirect or query.
        internal static string Controller(Uri uri)
        {
            if(uri==null || !uri.IsAbsoluteUri || uri.Scheme!="http" || uri.Host!=Host ||
               uri.Port!=80 || uri.UserInfo.Length!=0 || uri.Fragment.Length!=0) return null;
            if (!Regex.IsMatch(uri.AbsolutePath, @"^/(?:srun_portal_(?:pc|phone|success)|index(?:_\d+)?\.html)?$")) return null;
            Match m = Regex.Match(uri.Query, @"[?&]ac_id=([1-9][0-9]{0,4})(?:&|$)");
            return m.Success ? m.Groups[1].Value : null;
        }

        internal static string DiscoverFrom(string location, string body)
        {
            Uri next;
            if (Uri.TryCreate(location, UriKind.Absolute, out next)) return Controller(next);
            if (body == null) return null;
            var match = Regex.Match(body, @"(?i)https?://10\.0\.0\.55(?::80)?/[^""'<>\s]+");
            return match.Success && Uri.TryCreate(WebUtility.HtmlDecode(match.Value), UriKind.Absolute, out next)
                ? Controller(next) : null;
        }

        internal string FindController()
        {
            string ac = null;
            foreach (var url in new [] {"http://www.bit.edu.cn/", "http://www.msftconnecttest.com/connecttest.txt"})
            {
                try
                {
                    var first = Read(url,false);
                    ac = DiscoverFrom(first.Location, first.Body);
                    if (ac != null) break;
                }
                catch (WebException) { }
                catch (IOException) { }
            }
            // Some gateways redirect via an intermediate page. Ask the BIT portal for
            // the current controller rather than relying on a numeric default.
            if (ac == null)
            {
                var local = Read(Root + "/index_1.html", false);
                ac = DiscoverFrom(local.Location, local.Body);
                if (ac == null && local.Location != null && local.Location.StartsWith("/",StringComparison.Ordinal))
                    ac = Controller(new Uri(new Uri(Root),local.Location));
            }
            if (ac == null) return null;
            string pageUrl = Root + "/srun_portal_pc?ac_id=" + ac + "&theme=bit";
            string page = Read(pageUrl,false).Body;
            if (!page.Contains("jquery.srun.portal.js") || !page.Contains("id=\"password\"") ||
                !page.Contains("id=\"username\"") || !page.Contains("id=\"ac_id\"") ||
                !page.Contains("bit.edu.cn") || page.Contains("id=\"otp\"") || page.Contains("id=\"captcha\"")) return null;
            foreach (Match input in Regex.Matches(page, @"(?i)<input\b[^>]*>"))
            {
                string tag = input.Value;
                var m = Regex.Match(tag, @"\bvalue=[""']([^""']*)[""']");
                if (tag.Contains("id=\"ac_id\"") && m.Groups[1].Value != ac) return null;
                if (tag.Contains("id=\"user_ip\"") && m.Groups[1].Value.Length>0 && m.Groups[1].Value!=Address) return null;
            }
            loginPage=pageUrl;
            return ac;
        }
    }
}
