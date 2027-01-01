using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The cannibals in a room. They are not network objects: the host sends one small message ten times a second with the time of day
    /// and, for each cannibal, where it is and how many things it has done, and every device moves its own bodies. It is the same code
    /// as playing alone, a lost message only matters for a tenth of a second, and whoever joins late sees them at once.
    ///  host to all: the state (unreliable, in order). Device to host: where its survivor looks, crouching, noise (five times a second,
    ///  unreliable), its blows, and the HORA button (reliable).
    /// The host's clock is everybody's clock.
    /// </summary>
    public partial class CannibalDirector
    {
        const string StateMessage = "wilds.cannibals", WatchMessage = "wilds.watch", BlowMessage = "wilds.blow", HourMessage = "wilds.hour";
        const float StateEvery = 0.1f, IdleEvery = 0.5f, WatchEvery = 0.2f;
        const int StateBytes = 21;

        struct Watcher { public float yaw, at; public bool crouched, noisy; }
        readonly Dictionary<ulong, Watcher> watchers = new Dictionary<ulong, Watcher>();
        CustomMessagingManager messages;
        float nextState, nextWatch, lastState, hourSeen = -1f, hourHold;
        readonly byte[] heardActs = new byte[32]; readonly bool[] present = new bool[32];

        void Listen(CustomMessagingManager to)
        {
            if (messages == to) return;
            if (messages != null && network != null && network.CustomMessagingManager == messages)
                foreach (var m in new[] { StateMessage, WatchMessage, BlowMessage, HourMessage }) messages.UnregisterNamedMessageHandler(m);
            messages = to; watchers.Clear(); hourSeen = -1f; lastState = Time.time;
            if (messages == null) return;
            messages.RegisterNamedMessageHandler(StateMessage, OnState);
            messages.RegisterNamedMessageHandler(WatchMessage, OnWatch);
            messages.RegisterNamedMessageHandler(BlowMessage, OnBlow);
            messages.RegisterNamedMessageHandler(HourMessage, OnHour);
        }

        // ------------------------------------------------------------------ host

        void HostTick()
        {
            if (Time.time < nextState || messages == null) return;
            int n = 0; for (int i = 0; i < bodies.Count; i++) if (bodies[i].Active) n++;
            nextState = Time.time + (n > 0 ? StateEvery : IdleEvery);
            if (network.ConnectedClientsIds.Count < 2) return;
            using var w = new FastBufferWriter(8 + n * StateBytes, Allocator.Temp);
            w.WriteValueSafe(timeOfDay != null ? timeOfDay.time : 0f);
            w.WriteValueSafe((byte)n);
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i]; if (!b.Active) continue;
                var m = minds[i];
                w.WriteValueSafe((byte)i); w.WriteValueSafe(b.Life);
                w.WriteValueSafe((byte)((b.Stalking ? 1 : 0) | (b.Menacing ? 2 : 0) | (b.Dead ? 4 : 0)));
                w.WriteValueSafe(m.act); w.WriteValueSafe(m.acts);
                w.WriteValueSafe(b.transform.position);
                w.WriteValueSafe((ushort)(Mathf.Repeat(b.transform.eulerAngles.y, 360f) * 182f));
            }
            foreach (ulong id in network.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) messages.SendNamedMessage(StateMessage, id, w, NetworkDelivery.UnreliableSequenced);
        }

        void OnWatch(ulong sender, FastBufferReader r)
        {
            if (!network.IsServer) return;
            r.ReadValueSafe(out ushort yaw); r.ReadValueSafe(out byte flags);
            watchers[sender] = new Watcher { yaw = yaw / 182f, at = Time.time, crouched = (flags & 1) != 0, noisy = (flags & 2) != 0 };
        }

        void OnBlow(ulong sender, FastBufferReader r)
        {
            if (!network.IsServer || Now != Role.Host) return;
            r.ReadValueSafe(out byte slot); r.ReadValueSafe(out byte life); r.ReadValueSafe(out byte damage);
            Prey by = null; for (int i = 0; i < preys.Count; i++) if (preys[i].id == sender) by = preys[i];
            if (by == null || !by.alive || slot >= bodies.Count || (bodies[slot].transform.position - by.pos).magnitude > 5f) return;      // both moved meanwhile: a little more than an arm
            Wound(slot, life, Mathf.Min((int)damage, 35), by);
        }

        void OnHour(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out float t);
            if (network.IsServer && timeOfDay != null && t >= 0f && t < 1f) { timeOfDay.time = t; nextState = 0f; }
        }

        // ------------------------------------------------------------------ the other devices

        void ClientTick()
        {
            if (messages == null) return;
            if (Time.time - lastState > 4f) for (int i = 0; i < bodies.Count; i++) if (bodies[i].Active) bodies[i].Vanish();
            Hour();
            if (Time.time < nextWatch) return;
            nextWatch = Time.time + WatchEvery;
            for (int i = 0; i < preys.Count; i++)
            {
                if (!preys[i].local) continue;
                using var w = new FastBufferWriter(4, Allocator.Temp);
                w.WriteValueSafe((ushort)(Mathf.Repeat(preys[i].yaw, 360f) * 182f));
                w.WriteValueSafe((byte)((preys[i].crouched ? 1 : 0) | (Time.time < localNoise ? 2 : 0)));
                messages.SendNamedMessage(WatchMessage, NetworkManager.ServerClientId, w, NetworkDelivery.UnreliableSequenced);
            }
        }

        /// <summary>A jump of this device's clock that the host did not ask for is somebody pressing HORA here: the host sets it for everybody.</summary>
        void Hour()
        {
            if (timeOfDay == null) return;
            float t = timeOfDay.time, moved = hourSeen < 0f ? 0f : Mathf.Repeat(t - hourSeen, 1f);
            hourSeen = t;
            if (moved < 0.01f || moved > 0.995f) return;
            hourHold = Time.time + 1f;
            using var w = new FastBufferWriter(4, Allocator.Temp);
            w.WriteValueSafe(t);
            messages.SendNamedMessage(HourMessage, NetworkManager.ServerClientId, w);
        }

        void SendBlow(Cannibal c, int damage)
        {
            if (messages == null) return;
            using var w = new FastBufferWriter(4, Allocator.Temp);
            w.WriteValueSafe((byte)c.Slot); w.WriteValueSafe(c.Life); w.WriteValueSafe((byte)damage);
            messages.SendNamedMessage(BlowMessage, NetworkManager.ServerClientId, w);
        }

        void OnState(ulong sender, FastBufferReader r)
        {
            if (sender != NetworkManager.ServerClientId || network.IsServer) return;
            float gap = Time.time - lastState; lastState = Time.time;
            r.ReadValueSafe(out float hour); r.ReadValueSafe(out byte n);
            if (timeOfDay != null && Time.time >= hourHold)
            {
                float off = Mathf.Abs(Mathf.DeltaAngle(timeOfDay.time * 360f, hour * 360f)) / 360f;
                if (off > 0.0008f) { timeOfDay.time = hour; hourSeen = hour; }               // about a second of the day's twenty minutes
            }
            if (Now != Role.Client) return;
            for (int i = 0; i < bodies.Count; i++) present[i] = false;
            for (int k = 0; k < n; k++)
            {
                r.ReadValueSafe(out byte slot); r.ReadValueSafe(out byte life); r.ReadValueSafe(out byte flags); r.ReadValueSafe(out byte act); r.ReadValueSafe(out byte acts);
                r.ReadValueSafe(out Vector3 p); r.ReadValueSafe(out ushort y);
                if (slot >= bodies.Count || act > (byte)CannibalAct.DieSlow) return;
                var b = bodies[slot]; float yaw = y / 182f; present[slot] = true;
                bool fresh = !b.Active || b.Life != life;
                if (fresh) { if (b.Active) b.Vanish(); b.Appear(p, yaw, life, night, true); heardActs[slot] = acts; }
                else b.MoveTo(p, yaw, gap);
                b.Stalking = (flags & 1) != 0; b.Menacing = (flags & 2) != 0;
                bool dead = (flags & 4) != 0;
                // the last thing it did, once. A death is never missed, even by whoever joins later
                if (acts != heardActs[slot] || (dead && !b.Dead)) { heardActs[slot] = acts; if (act != 0 && !b.Dead) b.Play((CannibalAct)act); }
            }
            for (int i = 0; i < bodies.Count; i++) if (!present[i] && bodies[i].Active) bodies[i].Vanish();
        }
    }
}
