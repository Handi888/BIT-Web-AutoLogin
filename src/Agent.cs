using System;
using System.Diagnostics;
using System.IO;

using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Threading;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BitWeb
{
    internal enum Result { Outside, Connected, OnlineNoInternet, Missing, Paused, Retry, Sent, SignedIn, Rejected, Temporary, Unconfirmed, Manual }

    internal interface IPortal
    {
        bool Current();
        bool Internet();
        string State();
        string Controller();
        string Challenge(string user);
        Result Submit(string message);
        string Ip { get; }
    }

    internal sealed class Gateway : IPortal
    {
        readonly Portal page;
        internal Gateway(string ip) { page = new Portal(ip); }
        public string Ip { get { return page.Address; } }
        public bool Current() { return page.Current(); }
        public bool Internet() { return page.Internet(); }
        public string State() { string unused; return page.State(out unused); }
        public string Controller() { AccessId=page.FindController(); return AccessId; }
        public string Challenge(string user)
        {
            var data=page.Request("get_challenge","&username="+Uri.EscapeDataString(user)+"&ip="+Ip);
            if (Portal.Field(data,"error")!="ok" || Portal.Field(data,"client_ip")!=Ip) return null;
            return Portal.Field(data,"challenge");
        }
        // Only known categories, never account, query, challenge or raw server message.
        internal static Result Classify(Dictionary<string,object> data, out string label)
        {
            string error=Portal.Field(data,"error");
            string details=Portal.Field(data,"ecode")+" "+error+" "+Portal.Field(data,"error_msg")+" "+Portal.Field(data,"res");
            string code=Regex.Match(details,@"\bE[0-9]{4,5}\b").Value;
            if (error=="ok" || error=="ip_already_online_error" || code=="E2620" || code=="E6526")
            {
                label="网关已接受或提示在线";
                return Result.Sent;
            }
            label=code;
            switch(code)
            {
                case "E2531": case "E2533": case "E2553": case "E2901": case "E6501": case "E6506":
                    return Result.Rejected;
                case "E2532": case "E6504": case "E6511": case "E6513": case "E6523": case "E6525":
                    return Result.Temporary;
                case "E2535": case "E2536": case "E2606": case "E2616": case "E2621": case "E6512":
                case "E6515": case "E6516": case "E6517": case "E6519": case "E6520":
                    return Result.Manual;
            }
            if(Regex.IsMatch(details,@"(?i)ldap_bind error|ldap_first_entry error|密码错误|账号或密码|password[_ ]error"))
            { label="账号验证未通过"; return Result.Rejected; }
            if(Regex.IsMatch(details,@"(?i)speed_?limit|challenge_?expire|bas respond timeout|auth_resault_timeout|认证请求太频繁"))
            { label="网关限频、超时或临时令牌过期"; return Result.Temporary; }
            if(Regex.IsMatch(details,@"(?i)sign_?error|checksum|chksum|签名错误|timestamp_?error"))
                label="签名或时间戳异常";
            else if(Regex.IsMatch(details,@"(?i)captcha|vcode|verify_?code|enter_?cas_?account|验证码"))
            { label="需要网页验证"; return Result.Manual; }
            else if (label=="")
            {
                switch(error)
                {
                    case "login_error": case "auth_error": case "params_error": case "type_error":
                    case "challenge_error": case "no_response_data_error": case "srun_portal_server_error":
                    case "ip_error": case "user_error": case "info_error": case "unknown_error":
                        label=error; break;
                    default: label="未识别的响应"; break;
                }
            }
            return Result.Unconfirmed;
        }
        public Result Submit(string query)
        {
            string label;
            var r=Classify(page.Request("srun_portal",query),out label);
            Storage.Log("校园网认证响应（接入点编号 "+AccessId+"）  "+label+"。");
            return r;
        }
        private string AccessId;
    }

    internal static class Login
    {
        // Require explicit offline status, a confirmed portal and a matching network.
        // Only one submission is allowed for this attempt. A timeout is ambiguous.
        internal static Result Run(IPortal server, Func<bool> allowed, Func<string[]> credentials, Action mark)
        {
            if (!server.Current()) return Result.Outside;
            if (server.Internet()) return Result.Connected;
            var state=server.State();
            if (state=="online") return Result.OnlineNoInternet;
            if (state!="offline") return Result.Retry;
            if (!allowed()) return Result.Paused;
            var ac=server.Controller();
            if (String.IsNullOrEmpty(ac)) return Result.Retry;
            if (!server.Current()) return Result.Outside;
            state=server.State();
            if (state=="online") return Result.OnlineNoInternet;
            if (state!="offline") return Result.Retry;
            string[] pair=credentials();
            if (pair==null) return Result.Missing;
            string data;
            try
            {
                string token=server.Challenge(pair[0]);
                if(String.IsNullOrEmpty(token)) return Result.Retry;
                data=Srun.Parameters(pair[0],pair[1],server.Ip,ac,token);
            }
            finally { Array.Clear(pair,0,pair.Length); }
            if (!server.Current()) return Result.Outside;
            if (!allowed()) return Result.Paused;
            mark();
            return server.Submit(data);
        }
    }

    internal static class Agent
    {
        internal static readonly string Unique = AppPaths.Scope + ".Worker";
        internal static readonly string CheckEvent = AppPaths.Scope + ".Check";
        internal static readonly string StopEvent = AppPaths.Scope + ".Exit";
        static EventWaitHandle stop, trigger;
        static readonly AutoResetEvent changed=new AutoResetEvent(false);
        static bool canTry=true;
        static bool hasSubmitted=false;

        static bool Allowed()
        {
            return !stop.WaitOne(0) && Storage.HasLogin && canTry && !File.Exists(Storage.Pause) &&
                (!File.Exists(Storage.LastTry) ||
                 (DateTime.UtcNow-File.GetLastWriteTimeUtc(Storage.LastTry)).TotalMinutes >= 10);
        }

        static void Mark()
        {
            File.WriteAllText(Storage.LastTry,"pending");
            canTry=false;
            hasSubmitted=true;
        }

        static Result Attempt(string ip)
        {
            hasSubmitted=false;
            var gate=new Gateway(ip);
            try
            {
                Result result=Login.Run(gate,Allowed,delegate { return Storage.HasLogin?Storage.Load():null; },Mark);
                // A single bounded retry only when the gateway explicitly requested a wait.
                if(result==Result.Temporary && !stop.WaitOne(0))
                {
                    Storage.Log("网关提示临时故障，等待 65 秒后重新检查。最多补试一次。");
                    if(stop.WaitOne(65000) || !gate.Current()) return Result.Outside;
                    result=Login.Run(new Gateway(ip),
                        delegate { return !stop.WaitOne(0) && Storage.HasLogin && !File.Exists(Storage.Pause) && File.Exists(Storage.LastTry); },
                        delegate {return Storage.HasLogin?Storage.Load():null;},Mark);
                }
                if(result==Result.Connected)
                {
                    if(File.Exists(Storage.LastTry)) File.Delete(Storage.LastTry);
                    return result;
                }
                if (result==Result.Rejected)
                {
                    if (Storage.HasLogin && File.Exists(Storage.LastTry)) File.WriteAllText(Storage.Pause,"review");
                    return result;
                }
                if (result==Result.Paused && !canTry && !File.Exists(Storage.Pause))
                    return Result.Sent; // Watch for connectivity only, never submit again in the same session.
                if (result==Result.Sent || result==Result.Unconfirmed || result==Result.Temporary || result==Result.Manual)
                {
                    for (int i=0;i<(result==Result.Sent?3:1);i++)
                    {
                        if (stop.WaitOne(2000) || !gate.Current()) return Result.Sent;
                        if (gate.Internet())
                        {
                            File.Delete(Storage.LastTry);
                            return Result.SignedIn;
                        }
                    }
                }
                return result;
            }
            catch(CryptographicException) { return Result.Missing; }
            catch(Exception) { return hasSubmitted ? Result.Sent : Result.Retry; }
        }

        static string Status(Result r)
        {
            switch(r)
            {
                case Result.Outside: return "等待 BIT-Web，请检查 Wi-Fi、IP 和校园 DNS。";
                case Result.Connected: return "外网已通，未提交登录请求。";
                case Result.OnlineNoInternet: return "校园网显示在线，暂未验证外网。稍后复查。";
                case Result.Missing: return "无法读取本机登录信息，请打开设置重新保存。";
                case Result.Paused: return "已暂停自动提交。请检查账户设置或稍后重试。";
                case Result.SignedIn: return "已自动登录并验证外网可用。";
                case Result.Rejected: return "网关报告账号或密码异常，已暂停提交。请核对账号和密码，重新保存后恢复。";
                case Result.Temporary: return "校园网仍暂时不可用，本次不再提交。";
                case Result.Manual: return "请通过学校认证页检查账户状态、在线设备或网页验证。本次不再提交。";
                case Result.Unconfirmed: return "暂未确认登录结果，本次不再提交。请查看上方的网关响应。";
                case Result.Sent: return "已尝试认证，尚未确认联网。本次连接不重复提交。";
                default: return "暂未确认校园网状态，未提交登录请求。";
            }
        }

        static void ObserveChanges(object sender, EventArgs args) { changed.Set(); }
        static void OnPower(object sender,PowerModeChangedEventArgs e) { if(e.Mode==PowerModes.Resume) changed.Set(); }

        internal static int Watch()
        {
            bool owner;
            using(var single=new Mutex(true,Unique,out owner))
            {
                if(!owner) return 0;
                using(stop=new EventWaitHandle(false, EventResetMode.ManualReset,StopEvent))
                using(trigger=new EventWaitHandle(false,EventResetMode.AutoReset,CheckEvent))
                {
                    if (!Storage.HasLogin) return 0;
                    Storage.Log("已启动 BIT-Web 自动登录。");
                    try { NetworkChange.NetworkAddressChanged+=ObserveChanges; NetworkChange.NetworkAvailabilityChanged+=ObserveChanges; }
                    catch (Exception) { }
                    try { SystemEvents.PowerModeChanged+=OnPower; } catch (Exception) { }
                    var handles=new WaitHandle[]{stop,trigger,changed};
                    string previous=null;
                    DateTime due=DateTime.MinValue;
                    int retries=0;
                    Result? lastResult=null;
                    int signal=1;
                    bool resumed=false;
                    while(!stop.WaitOne(0))
                    {
                        var now=DateTime.UtcNow;
                        string ip=CampusNetwork.GetAddress();


                        bool localChange=ip!=previous || resumed;
                        if(localChange || signal==1 || signal==2)
                        {
                            // A reconnect may reuse the same DHCP lease. The persistent
                            // cooldown and explicit rejection flag still take priority.
                            if(localChange || signal==1) canTry=true;
                            if(signal==1 || localChange) lastResult=null;
                            retries=0;
                            due=now;
                            if(signal==2 && !localChange) due=now.AddSeconds(3);
                            previous=ip;
                        }
                        if(ip==null)
                        {
                            if(lastResult!=Result.Outside) Storage.Log(Status(Result.Outside));
                            lastResult=Result.Outside;
                            due=DateTime.MaxValue;
                        }
                        else if(now>=due)
                        {
                            var r=Attempt(ip);
                            if(stop.WaitOne(0)) break;
                            if(r!=lastResult) Storage.Log(Status(r));
                            lastResult=r;
                            if(r==Result.Connected || r==Result.SignedIn) canTry=true;
                            due=DateTime.MaxValue;
                            if(r==Result.Retry || r==Result.Outside || r==Result.OnlineNoInternet || r==Result.Sent)
                            {
                                int[] backoff={5,12,25,45,90,180};
                                if(retries<backoff.Length) due=DateTime.UtcNow.AddSeconds(backoff[retries++]);
                            }
                            if (r==Result.Paused && !File.Exists(Storage.Pause) && File.Exists(Storage.LastTry) && canTry)
                                due=File.GetLastWriteTimeUtc(Storage.LastTry).AddMinutes(10).AddSeconds(1);
                        }
                        int wait=(int)Math.Max(250,Math.Min(25000,(due-DateTime.UtcNow).TotalMilliseconds));
                        var beforeWait=DateTime.UtcNow;
                        signal=WaitHandle.WaitAny(handles,wait);
                        resumed=(DateTime.UtcNow-beforeWait).TotalSeconds>70;
                        if(signal==0) break;
                    }
                    Storage.Log("已停止 BIT-Web 自动登录。");
                }
            }
            return 0;
        }
    }
}
