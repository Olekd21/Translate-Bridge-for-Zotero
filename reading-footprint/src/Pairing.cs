using System;
using System.Security.Cryptography;
namespace ReadingFootprint {
    // 连接票据只在用户点击连接后创建；两分钟失效、仅能兑换一次。
    public sealed class Pairing {
        string pending="";DateTime expires;
        readonly object gate=new object();
        public string Create(DateTime now){lock(gate){var bytes=new byte[24];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);pending=BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();expires=now.AddMinutes(2);return pending;}}
        public bool Redeem(string ticket,DateTime now){lock(gate){if(String.IsNullOrEmpty(pending)||String.IsNullOrEmpty(ticket)||now>expires||ticket!=pending)return false;pending="";return true;}}
    }
}
