using System;
using System.Text;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace BitWeb
{
    // BIT's SRBX1 challenge-response, matching the official portal's username/password form.
    // No remote script is executed. The HTTP transport itself is not authenticated.
    internal static class Srun
    {
        const string Standard64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        const string Portal64 = "LVoJPiCN2R8G90yg+hmFHuacZ1OWMnrsSTXkYpUq/3dlbfKwv6xztjI7DeBE45QA";

        private static string Stringify(string value)
        {
            var b = new StringBuilder("\"");
            foreach (char c in value)
            {
                switch(c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    case '\b': b.Append("\\b"); break;
                    case '\f': b.Append("\\f"); break;
                    default:
                        if(c<32) b.Append("\\u"+((int)c).ToString("x4"));
                        else b.Append(c);
                        break;
                }
            }
            return b.Append('"').ToString();
        }

        private static uint[] Pack(string value, bool appendLength)
        {
            int count=(value.Length+3)/4;
            uint[] v=new uint[count+(appendLength ? 1 : 0)];
            for(int i=0;i<value.Length;i++) v[i/4] |= (uint)value[i] << (8*(i%4));
            if(appendLength) v[count]=(uint)value.Length;
            return v;
        }

        private static string Encode(string payload, string token)
        {
            uint[] v=Pack(payload,true), key=Pack(token,false);
            uint sum=0, prev=v[v.Length-1];
            unchecked
            {
                for(int round=0;round<6+52/v.Length;round++)
                {
                    sum+=0x9e3779b9u;
                    int offset=(int)((sum>>2)&3);
                    for(int i=0;i<v.Length;i++)
                    {
                        uint next=v[(i+1)%v.Length];
                        uint delta=((prev>>5)^(next<<2)) + (((next>>3)^(prev<<4))^(sum^next))
                            + (key[(i%4)^offset]^prev);
                        v[i] += delta;
                        prev=v[i];
                    }
                }
            }
            byte[] raw=new byte[4*v.Length];
            Buffer.BlockCopy(v,0,raw,0,raw.Length);
            var encoded=new StringBuilder("{SRBX1}");
            foreach(char c in Convert.ToBase64String(raw))
                encoded.Append(c=='=' ? c : Portal64[Standard64.IndexOf(c)]);
            return encoded.ToString();
        }

        private static string Digest(HashAlgorithm hash, string value)
        {
            byte[] bytes=Encoding.UTF8.GetBytes(value);
            using(hash)
            {
                try { return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant(); }
                finally { Array.Clear(bytes,0,bytes.Length); }
            }
        }

        internal static string Parameters(string user,string password,string ip,string ac,string token)
        {
            if(!Regex.IsMatch(token,@"\A[0-9A-Fa-f]{64}\z") || !Regex.IsMatch(ac,@"\A[1-9][0-9]{0,4}\z"))
                throw new InvalidDataException();
            string body="{\"username\":"+Stringify(user)+",\"password\":"+Stringify(password)
                +",\"ip\":"+Stringify(ip)+",\"acid\":"+Stringify(ac)+",\"enc_ver\":\"srun_bx1\"}";
            string info=Encode(body,token);
            string mac=Digest(new HMACMD5(Encoding.UTF8.GetBytes(token)),password);
            string signature=Digest(SHA1.Create(),token+String.Join(token,new [] {user,mac,ac,ip,"200","1",info}));
            return "&action=login&username="+Uri.EscapeDataString(user)+"&password="+Uri.EscapeDataString("{MD5}"+mac)
                +"&ac_id="+ac+"&ip="+ip+"&chksum="+signature+"&info="+Uri.EscapeDataString(info)
                +"&n=200&type=1&os=Windows+10&name=Windows&double_stack=0&ignore=2&cas_account=&cas_password=";
        }
    }
}
