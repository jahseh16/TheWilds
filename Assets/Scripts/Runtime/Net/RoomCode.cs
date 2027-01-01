using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The 6-number room code for players on the same Wi-Fi. It is the host's own address written as a number, so no server,
    /// no internet and no broadcast search is needed: five digits carry the last two parts of the address (192.168.[1].[20]),
    /// the sixth catches a mistyped or swapped digit. The joining device takes the first two parts from its own address,
    /// which is the same on one Wi-Fi.
    /// </summary>
    public static class RoomCode
    {
        public const int Length = 6;
        const uint Mix = 40503;                  // odd: every address keeps its own code, and neighbours do not look alike

        // Damm's table: any single wrong digit and any swap of two neighbours gives a different check digit
        static readonly byte[,] Damm =
        {
            { 0, 3, 1, 7, 5, 9, 8, 6, 4, 2 }, { 7, 0, 9, 2, 1, 5, 4, 8, 6, 3 }, { 4, 2, 0, 6, 8, 7, 1, 3, 5, 9 }, { 1, 7, 5, 0, 9, 8, 3, 4, 2, 6 },
            { 6, 1, 2, 3, 0, 4, 5, 9, 7, 8 }, { 3, 6, 7, 4, 2, 0, 9, 5, 8, 1 }, { 5, 8, 6, 9, 7, 2, 0, 1, 3, 4 }, { 8, 9, 4, 5, 3, 6, 2, 0, 1, 7 },
            { 9, 4, 3, 8, 6, 1, 7, 2, 0, 5 }, { 2, 5, 8, 1, 4, 3, 6, 7, 9, 0 }
        };

        public static string Encode(IPAddress host)
        {
            var b = host.GetAddressBytes();
            uint mixed = (uint)((b[2] << 8) | b[3]) * Mix & 0xFFFF;
            string digits = mixed.ToString("D5");
            return digits + Check(digits);
        }

        /// <summary>The host's address for a code typed on a device whose address is `own`. False: the code is mistyped.</summary>
        public static bool TryDecode(string code, IPAddress own, out IPAddress host)
        {
            host = null;
            if (code == null || code.Length != Length || own == null) return false;
            foreach (char c in code) if (c < '0' || c > '9') return false;
            string digits = code.Substring(0, 5);
            uint mixed = uint.Parse(digits);
            if (mixed > 0xFFFF || Check(digits) != code[5] - '0') return false;
            uint inverse = Mix;                                          // of Mix modulo 2^16 (Newton: each turn doubles the right bits)
            for (int i = 0; i < 4; i++) inverse = unchecked(inverse * (2 - Mix * inverse));
            uint tail = unchecked(mixed * inverse) & 0xFFFF;
            var b = own.GetAddressBytes();
            host = new IPAddress(new[] { b[0], b[1], (byte)(tail >> 8), (byte)tail });
            return true;
        }

        /// <summary>"482913" -> "482 913".</summary>
        public static string Pretty(string code) => code != null && code.Length == Length ? code.Substring(0, 3) + " " + code.Substring(3) : code;

        static int Check(string digits)
        {
            int k = 0;
            foreach (char c in digits) k = Damm[k, c - '0'];
            return k;
        }

        // ---------- this device's address ----------

        /// <summary>This device's address on the Wi-Fi (or its own hotspot, or a cable); null when there is none. Mobile data and
        /// VPN addresses never count: the other player cannot reach them.</summary>
        public static IPAddress LocalAddress()
        {
            var found = new List<(string name, IPAddress ip)>();
#if UNITY_ANDROID && !UNITY_EDITOR
            try { AndroidAddresses(found); } catch (Exception e) { Debug.LogWarning("[Red] " + e.Message); }
#endif
            if (found.Count == 0)
            {
                try
                {
                    foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.OperationalStatus == OperationalStatus.Down) continue;
                        foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                            if (ua.Address.AddressFamily == AddressFamily.InterNetwork) found.Add((ni.Name, ua.Address));
                    }
                }
                catch (Exception e) { Debug.LogWarning("[Red] " + e.Message); }
            }
            return Best(found);
        }

        internal static IPAddress Best(List<(string name, IPAddress ip)> found)
        {
            IPAddress best = null; int top = 0;
            foreach (var (name, ip) in found)
            {
                int s = Rank(name.ToLowerInvariant(), ip);
                if (s > top) { top = s; best = ip; }
            }
            return best;
        }

        static int Rank(string name, IPAddress ip)
        {
            var b = ip.GetAddressBytes();
            if (b[0] == 127 || b[0] == 0 || (b[0] == 169 && b[1] == 254)) return 0;
            foreach (string no in new[] { "rmnet", "ccmni", "pdp", "wwan", "ppp", "tun", "tap", "wg", "tailscale", "docker", "br-", "veth", "virbr", "vmnet", "dummy" })
                if (name.Contains(no)) return 0;
            bool home = b[0] == 192 && b[1] == 168 || b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] < 32;
            int s = name.StartsWith("wl") ? 6 : name.Contains("ap") || name.StartsWith("swlan") ? 5 : name.StartsWith("e") ? 4 : name.StartsWith("p2p") ? 1 : 2;
            return home ? s + 10 : s;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Java's list instead of .NET's: .NET reads the state of each interface from /sys, which Android closes to apps
        static void AndroidAddresses(List<(string, IPAddress)> found)
        {
            using var cls = new AndroidJavaClass("java.net.NetworkInterface");
            using var all = cls.CallStatic<AndroidJavaObject>("getNetworkInterfaces");
            while (all != null && all.Call<bool>("hasMoreElements"))
            {
                using var ni = all.Call<AndroidJavaObject>("nextElement");
                if (!ni.Call<bool>("isUp") || ni.Call<bool>("isLoopback")) continue;
                string name = ni.Call<string>("getName");
                using var ips = ni.Call<AndroidJavaObject>("getInetAddresses");
                while (ips.Call<bool>("hasMoreElements"))
                {
                    using var ip = ips.Call<AndroidJavaObject>("nextElement");
                    if (IPAddress.TryParse(ip.Call<string>("getHostAddress"), out var a) && a.AddressFamily == AddressFamily.InterNetwork) found.Add((name, a));
                }
            }
        }
#endif
    }
}
