using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;
using G = Wilds.CannibalGround;

namespace Wilds
{
    /// <summary>
    /// What the cannibals do once they are here. The pack decides, five times a second, for all of its people:
    ///  Patrol: they walk towards where somebody may be, until they see or hear a survivor (half as far if it crouches);
    ///  Watch: the shaman stands beside his trunk. Hide: he was seen, or somebody came close: he runs and disappears;
    ///  Menace: they come near, stand still and stare. Attack: two at most strike at once, each one with its turn, and the others
    ///  circle; Withdraw: they lose interest and walk away; Flee: their leader died, or most of them: they run.
    /// Every one of them carries out its order on its own (Drive): go there, at that speed, looking that way.
    /// </summary>
    public partial class CannibalDirector
    {
        enum Mode { Patrol, Watch, Hide, Menace, Attack, Withdraw, Flee }

        class Pack
        {
            public readonly List<Mind> men = new List<Mind>(5);
            public Mind head;                                    // leader or shaman: without him they flee
            public Prey prey; public bool stalker, arrived;
            public Mode mode; public int size;
            public float since, patience, looked, noticed, contact, away, wanted;
            public Vector3 goal; public float nextGoal;
        }

        class Mind
        {
            public Cannibal view; public CannibalType type; public Pack pack;
            public int hp; public bool dead; public float diedAt;
            public Vector3 pos, goal, face; public float speed, pace, arrive, heading;          // pace: how fast it is asked to go; speed: how fast it goes
            public float busyUntil, strikeAt, nextStrike, tokenUntil, steadyUntil;              // strikeAt 0 = no blow on its way
            public float ring, radius, nextRing, nextSteer, detourUntil, detour, side = 1f, lookBack, stuck; public Vector3 before;
            public byte act, acts;                                                              // last one, and how many so far: the other devices follow them
            public bool Token(float t) => t < tokenUntil;

            public void Reset(Pack k, Vector3 p, float yaw, float t)
            {
                pack = k; hp = type.hp; dead = false; pos = goal = before = p; face = p + G.Dir(yaw) * 10f; heading = yaw; speed = pace = 0f; arrive = 0.6f;
                busyUntil = strikeAt = tokenUntil = steadyUntil = detourUntil = stuck = 0f; nextStrike = t + Random.Range(0f, 1f); nextRing = nextSteer = 0f; lookBack = t + 1f;
                ring = yaw + 180f; radius = 5f; act = acts = 0; side = Random.value < 0.5f ? 1f : -1f;
            }
        }

        readonly List<Pack> packs = new List<Pack>(3);

        // ------------------------------------------------------------------ the pack

        void Turn(Pack k, Mode m)
        {
            if (k.mode == m) return;
            k.mode = m; k.since = now; k.arrived = false; k.looked = 0f; k.contact = now;
            for (int i = 0; i < k.men.Count; i++)
            {
                var c = k.men[i]; c.tokenUntil = 0f; c.stuck = 0f; c.nextRing = 0f; c.view.Menacing = c.view.Stalking = false;
                if (m == Mode.Attack) { c.ring = G.Yaw(c.pos - k.prey.pos); c.nextStrike = now + Random.Range(0.1f, 1.2f); }
            }
            switch (m)
            {
                case Mode.Menace:
                    k.patience = k.stalker ? Random.Range(28f, 42f) : night ? Random.Range(4f, 9f) : Random.Range(6f, 12f);
                    for (int i = 0; i < k.men.Count; i++)
                    {
                        // an arc on the side they come from, and the one who leads in the middle
                        var c = k.men[i]; int o = c == k.head || k.head == null && i == 0 ? 0 : i + 1;
                        c.ring = G.Yaw(Middle(k) - k.prey.pos) + (o == 0 ? 0f : ((o & 1) == 0 ? 1f : -1f) * (o / 2 + 0.5f) * Random.Range(13f, 19f));
                        c.radius = k.stalker ? Random.Range(15f, 19f) : Random.Range(12f, 16f); c.goal = Stand(k.prey.pos, c.ring, c.radius, c.pos);
                    }
                    break;
                case Mode.Attack:
                    var loud = k.head != null && !k.head.dead ? k.head : k.men[0];
                    Act(loud, CannibalAct.Shout, 1.1f);
                    break;
                case Mode.Hide: case Mode.Withdraw: case Mode.Flee:
                    k.away = G.Yaw(Middle(k) - k.prey.pos); k.nextGoal = 0f;
                    break;
            }
        }

        static Vector3 Middle(Pack k) { var s = Vector3.zero; for (int i = 0; i < k.men.Count; i++) s += k.men[i].pos; return s / Mathf.Max(1, k.men.Count); }

        /// <summary>A place at this distance round a point where one can stand; if there is none near that bearing, where it already is.</summary>
        Vector3 Stand(Vector3 centre, float bearing, float radius, Vector3 otherwise)
        {
            for (int i = 0; i < 7; i++)
            {
                var q = centre + G.Dir(bearing + ((i & 1) == 0 ? 1f : -1f) * (i + 1) / 2 * 12f) * radius;
                if (ground.Snap(ref q) && !ground.Trunk(q, 0.8f, out _)) return q;
            }
            return otherwise;
        }

        void Decide(Pack k, float dt)
        {
            if (k.men.Count == 0) { EndPack(k); return; }
            if (k.prey.body == null || !preys.Contains(k.prey))
            {
                k.prey = Anyone();
                if (k.prey == null) { k.prey = preys.Count > 0 ? preys[0] : null; if (k.prey == null) { while (k.men.Count > 0) Remove(k.men[0]); EndPack(k); return; } Turn(k, Mode.Withdraw); }
            }
            var p = k.prey;
            float near = float.MaxValue; bool looked = false;
            for (int i = 0; i < k.men.Count; i++) { near = Mathf.Min(near, G.Flat(k.men[i].pos - p.pos).magnitude); looked |= p.alive && LookedAt(p, k.men[i].pos); }
            if (looked) k.looked += dt;
            float spent = now - k.since;
            bool open = p.alive && now >= p.safeUntil;
            if (!open && k.mode != Mode.Withdraw && k.mode != Mode.Flee && k.mode != Mode.Hide && k.mode != Mode.Patrol)
            {
                // it is over for this one; another survivor close by is next
                Prey other = null; for (int i = 0; i < preys.Count; i++) if (preys[i].alive && now >= preys[i].safeUntil && G.Flat(preys[i].pos - Middle(k)).magnitude < 30f) other = preys[i];
                if (other != null) k.prey = other; else if (!p.alive && now - k.contact < 2.2f) { Calm(k); return; } else { Turn(k, Mode.Withdraw); return; }
                return;
            }

            switch (k.mode)
            {
                case Mode.Patrol: Patrol(k, p, dt); break;

                case Mode.Watch:
                    Order(k.men[0], k.men[0].pos, 0f, p.pos);
                    if (k.looked > 2f || near < 25f || spent > k.patience) Turn(k, Mode.Hide);
                    break;

                case Mode.Hide: Leave(k, 1f, 34f); break;
                case Mode.Flee: Leave(k, 1f, 40f); break;

                case Mode.Withdraw:
                    if (open && near < 7f && spent > 2f) { Turn(k, Mode.Attack); break; }
                    Leave(k, spent < 6f ? 0.3f : 0.7f, 38f);
                    break;

                case Mode.Menace:
                {
                    int there = 0;
                    for (int i = 0; i < k.men.Count; i++)
                    {
                        var c = k.men[i]; float left = G.Flat(c.goal - c.pos).magnitude, d = G.Flat(c.pos - p.pos).magnitude;
                        // from far away they come at a trot; the last stretch slowly, and at night the two of the patrol crouching
                        bool creep = night && c.type.kind != CannibalKind.Leader && c.type.kind != CannibalKind.Shaman && d < 30f && left > 0.8f;
                        if (left < 0.9f || c.stuck > 2f) there++;
                        c.view.Stalking = creep; c.view.Menacing = d < 30f && !creep && left < 1.5f;
                        Order(c, c.stuck > 2f ? c.pos : c.goal, d > 32f ? 3.8f : creep ? 1.15f : 1.4f, p.pos);
                    }
                    if (!k.arrived && (there == k.men.Count || spent > 30f)) { k.arrived = true; k.since = now; k.looked = 0f; if (!k.stalker && Random.value < 0.5f) Act(k.men[0], CannibalAct.Shout, 2f); break; }
                    if (near < (k.stalker ? 10f : 8f)) { Turn(k, Mode.Attack); break; }
                    if (near > (k.stalker ? 32f : 45f) && k.arrived) { Turn(k, k.stalker || !night ? Mode.Withdraw : Mode.Attack); break; }
                    if (!k.arrived) break;
                    if (k.stalker) { if (k.looked > 6f) Turn(k, Mode.Attack); else if (spent > k.patience) Turn(k, Mode.Withdraw); }
                    else if (spent > k.patience) Turn(k, Random.value < (night ? 1f : now < grace + 240f ? 0.35f : 0.65f) ? Mode.Attack : Mode.Withdraw);
                    break;
                }

                case Mode.Attack: Fight(k, p, near); break;
            }
        }

        /// <summary>The survivor is dead at their feet: they stand there for a moment.</summary>
        void Calm(Pack k) { for (int i = 0; i < k.men.Count; i++) { k.men[i].tokenUntil = 0f; Order(k.men[i], k.men[i].pos, 0f, k.prey.pos); } }

        void Patrol(Pack k, Prey p, float dt)
        {
            var mid = Middle(k);
            if (now >= k.nextGoal || G.Flat(k.goal - mid).magnitude < 4f)
            {
                k.nextGoal = now + Random.Range(18f, 30f);
                // not straight at the survivor: they do not know where it is, but they roam the part of the forest where it lives
                for (int i = 0; i < 10; i++)
                {
                    var q = p.pos + G.Dir(G.Yaw(mid - p.pos) + Random.Range(-80f, 80f)) * Random.Range(8f, 34f);
                    if (!ground.Snap(ref q) || ground.Trunk(q, 1f, out _) || ground.Way(mid, q) < 0.8f) continue;
                    k.goal = q; break;
                }
                if (k.goal == default) k.goal = mid;
            }
            float away = G.Flat(mid - p.pos).magnitude, pace = away > 55f ? 3.6f : 1.3f;
            var ahead = G.Flat(k.goal - mid).normalized; var side = new Vector3(ahead.z, 0f, -ahead.x);
            for (int i = 0; i < k.men.Count; i++)
            {
                var c = k.men[i]; float lag = Vector3.Dot(G.Flat(mid - c.pos), ahead);
                var at = k.goal + side * ((i - (k.men.Count - 1) * 0.5f) * 1.9f) - ahead * (c == k.head ? 0f : 1.2f + (i & 1));
                Order(c, at, pace * (lag > 3f ? 1.5f : lag < -3f ? 0.7f : 1f), at);
            }

            // somebody seen or heard?
            bool found = false; Prey whom = null; float strength = 0f;
            for (int j = 0; j < preys.Count && !found; j++)
            {
                var q = preys[j]; if (!q.alive || now < q.safeUntil) continue;
                for (int i = 0; i < k.men.Count; i++)
                {
                    float s = Notice(k.men[i], q);
                    if (s > strength) { strength = s; whom = q; }
                }
            }
            k.noticed = strength > 0f ? k.noticed + dt * (0.6f + strength) : Mathf.Max(0f, k.noticed - dt * 0.5f);
            if (k.noticed > 0.7f && whom != null) { k.prey = whom; k.noticed = 0f; Turn(k, Mode.Menace); return; }
            if (now - k.since > 210f) Turn(k, Mode.Withdraw);
        }

        /// <summary>How clearly this one notices a survivor, 0 = not at all. Crouching halves every distance.</summary>
        float Notice(Mind m, Prey p)
        {
            var to = G.Flat(p.pos - m.pos); float d = to.magnitude, k = p.crouched ? 0.5f : 1f;
            float hears = k * (now < p.noisyUntil ? 55f : p.pace > 4.5f ? 20f : p.pace > 0.5f ? 9f : 4f);
            if (d < hears) return 1f - 0.5f * d / hears;
            float sees = k * (night ? 26f : 38f) * (Mathf.Abs(Mathf.DeltaAngle(G.Yaw(to), m.heading)) < 65f ? 1f : 0.3f);
            return d < sees && ground.Sees(m.pos + Vector3.up * 1.6f, p.pos + Vector3.up * (p.crouched ? 0.9f : 1.5f)) ? 1f - 0.7f * d / sees : 0f;
        }

        /// <summary>Away from the survivors, and gone as soon as nobody can see it.</summary>
        void Leave(Pack k, float share, float hidden)
        {
            for (int i = k.men.Count - 1; i >= 0; i--)
            {
                var c = k.men[i]; float d = Nearest(c.pos);
                if ((d > hidden && !InView(c.pos)) || d > 95f || (c.stuck > 6f && !InView(c.pos, 2f) && d > 14f)) { bool last = k.men.Count == 1; Remove(c); if (last) { EndPack(k); return; } continue; }
                if (now >= c.nextRing || G.Flat(c.goal - c.pos).magnitude < 3f || c.stuck > 1.5f)
                {
                    c.nextRing = now + 3f;
                    float spread = c.stuck > 1.5f ? 130f : 30f; c.stuck = 0f;
                    for (int a = 0; a < 8; a++)
                    {
                        var q = c.pos + G.Dir(G.Yaw(c.pos - k.prey.pos) + Random.Range(-spread, spread) - (a * 14f)) * Random.Range(14f, 22f);
                        if (!ground.Snap(ref q) || (ground.Way(c.pos, q) < 0.9f && a < 7)) continue;
                        c.goal = q; break;
                    }
                }
                Order(c, c.goal, Mathf.Max(1.5f, c.type.speed * share), c.goal);
            }
        }

        // ------------------------------------------------------------------ the fight

        void Fight(Pack k, Prey p, float near)
        {
            int count = k.men.Count, turns = 0;
            if (k.size > 1 && k.head == null && count <= k.size / 2 && count == 1) { Turn(k, Mode.Flee); return; }
            for (int i = 0; i < count; i++) if (k.men[i].hp * 4 <= k.men[i].type.hp && count == 1) { Turn(k, Mode.Flee); return; }       // the last one, badly hurt
            if (near > 46f || now - k.contact > 28f) { Turn(k, Mode.Withdraw); return; }        // it got away, or it is where they cannot get

            for (int i = 0; i < minds.Length; i++) if (minds[i].pack != null && !minds[i].dead && minds[i].pack.prey == p && minds[i].Token(now)) turns++;
            while (turns < maxAttackers)
            {
                // the closest one that is ready. The shaman sends the others first
                Mind next = null; float best = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    var c = k.men[i];
                    if (c.Token(now) || now < c.nextStrike || now < c.busyUntil || (c.type.kind == CannibalKind.Shaman && count > 2)) continue;
                    float d = G.Flat(c.pos - p.pos).magnitude; if (d < best) { best = d; next = c; }
                }
                if (next == null) break;
                next.tokenUntil = now + 5f + best / next.type.speed; turns++;
            }

            for (int i = 0; i < count; i++)
            {
                var c = k.men[i]; float d = G.Flat(c.pos - p.pos).magnitude;
                if (c.Token(now))
                {
                    Order(c, p.pos, c.type.speed, p.pos, 1.25f);
                    if (d < 1.95f && now >= c.busyUntil && Mathf.Abs(c.pos.y - p.pos.y) < 1.7f) Strike(c, k);
                    continue;
                }
                bool shaman = c.type.kind == CannibalKind.Shaman;
                if (now >= c.nextRing)
                {
                    // round the survivor: a few steps, stop and stare, a few steps more
                    c.nextRing = now + Random.Range(1.8f, 3.4f); c.radius = shaman ? Random.Range(8f, 10f) : Random.Range(4f, 6f);
                    if (Random.value < 0.15f) c.side = -c.side;
                    c.ring = G.Yaw(c.pos - p.pos) + c.side * Random.Range(22f, 55f);
                }
                var at = p.pos + G.Dir(c.ring) * c.radius; if (!ground.Snap(ref at)) at = c.pos;
                Order(c, at, d > c.radius + 3.5f ? c.type.speed : d < 2.6f ? 3f : 1.9f, p.pos, 0.8f);
            }
        }

        // seconds until the blow lands and until it can move again, measured on the clips
        static void Timing(CannibalAct a, out float lands, out float ends)
        {
            switch (a) { case CannibalAct.Punch: lands = 0.34f; ends = 0.85f; break; case CannibalAct.Heavy: lands = 0.66f; ends = 1.25f; break; default: lands = 0.68f; ends = 1.5f; break; }
        }

        void Strike(Mind c, Pack k)
        {
            var a = Random.value < 0.7f ? c.type.strike : c.type.other;
            Timing(a, out float lands, out float ends);
            Act(c, a, ends); c.strikeAt = now + lands; k.contact = now;
        }

        void Impact(Mind c)
        {
            c.strikeAt = 0f; c.tokenUntil = 0f; c.nextStrike = now + Random.Range(1.4f, 3f); c.nextRing = 0f;
            var p = c.pack.prey;
            if (p.body == null || !p.alive || now < p.safeUntil) return;
            var to = p.pos - c.pos;
            if (Mathf.Abs(to.y) > 1.8f || G.Flat(to).magnitude > 2.15f || Mathf.Abs(Mathf.DeltaAngle(G.Yaw(to), c.heading)) > 70f) return;         // it stepped aside in time
            if (p.life != null) p.life.Wound(c.type.damage);
        }

        void Act(Mind c, CannibalAct a, float busy)
        {
            c.act = (byte)a; c.acts++; c.busyUntil = Mathf.Max(c.busyUntil, now + busy);
            c.view.Play(a);
        }

        /// <summary>A survivor's blow, already checked by whoever calls: alone by this device, in a room by the host.</summary>
        void Wound(int slot, byte life, int damage, Prey by)
        {
            if (slot < 0 || slot >= minds.Length) return;
            var c = minds[slot]; var k = c.pack;
            if (k == null || c.dead || c.view.Life != life) return;
            c.hp -= damage;
            k.contact = now; if (by != null) k.prey = by;
            if (c.hp <= 0)
            {
                c.dead = true; c.diedAt = now; c.speed = 0f; c.strikeAt = 0f; c.tokenUntil = 0f;
                float r = Random.value;
                Act(c, r < 0.2f ? CannibalAct.DieSlow : r < 0.55f && damage >= 25 ? CannibalAct.DieBack : CannibalAct.Die, 0f);
                k.men.Remove(c); c.pack = null;
                if (k.men.Count == 0) { EndPack(k); return; }
                if (c == k.head) Turn(k, Mode.Flee);                         // nobody tells them what to do any more
                else if (k.mode != Mode.Flee) Turn(k, Mode.Attack);
                return;
            }
            if (now >= c.steadyUntil)
            {
                // it loses its blow and its turn; but not again at once, or an axe would never let it answer
                c.steadyUntil = now + 1.7f; c.strikeAt = 0f; c.tokenUntil = 0f; c.nextStrike = Mathf.Max(c.nextStrike, now + 0.7f); c.busyUntil = 0f;
                Act(c, damage >= 25 ? CannibalAct.Stagger : CannibalAct.Hurt, damage >= 25 ? 0.6f : 0.35f);
            }
            else Act(c, CannibalAct.Flinch, 0f);
            if (k.mode != Mode.Flee && k.mode != Mode.Attack && !(k.stalker && k.men.Count == 1)) Turn(k, Mode.Attack);
            else if (k.stalker && k.men.Count == 1 && k.mode == Mode.Watch) Turn(k, Mode.Hide);
        }

        // ------------------------------------------------------------------ the body

        static void Order(Mind c, Vector3 goal, float pace, Vector3 face, float arrive = 0.6f) { c.goal = goal; c.pace = pace; c.face = face; c.arrive = arrive; }

        static readonly float[] Detours = { 30f, 60f, 90f, 120f, 155f };

        void Drive(Mind c, float dt)
        {
            if (c.strikeAt > 0f && now >= c.strikeAt) Impact(c);
            var to = G.Flat(c.goal - c.pos); float d = to.magnitude;
            bool busy = now < c.busyUntil, going = !busy && c.pace > 0f && d > c.arrive;
            float wanted = going ? G.Yaw(to) : G.Yaw(c.face - c.pos);

            if (going && now >= c.nextSteer)
            {
                c.nextSteer = now + 0.15f;
                float look = Mathf.Clamp(c.pace * 0.5f, 0.9f, 2.8f); look = Mathf.Min(look, Mathf.Max(0.5f, d));
                if (!ground.Open(c.pos, wanted, look))
                    for (int i = 0; i < Detours.Length * 2; i++)
                    {
                        // first along the side it already took, so it goes round things instead of trembling in front of them
                        float turn = Detours[i / 2] * ((i & 1) == 0 ? c.side : -c.side);
                        if (!ground.Open(c.pos, wanted + turn, look)) continue;
                        c.side = Mathf.Sign(turn); c.detour = wanted + turn; c.detourUntil = now + 0.45f; c.nextSteer = now + 0.3f;
                        break;
                    }
            }
            if (going && now < c.detourUntil) wanted = c.detour;
            c.heading = Mathf.MoveTowardsAngle(c.heading, wanted, (going ? 300f : busy ? 120f : 200f) * dt);

            // turning on the spot first, then walking; slower when it gets there
            float ask = going ? Mathf.Min(c.pace, Mathf.Max(1.1f, (d - c.arrive) * 3f)) * Mathf.Clamp01(1.25f - Mathf.Abs(Mathf.DeltaAngle(c.heading, wanted)) / 90f) : 0f;
            if (c.strikeAt > 0f && d > 1.15f) ask = 1.6f;                                     // leans into its blow
            c.speed = Mathf.MoveTowards(c.speed, ask, (ask > c.speed ? 9f : 14f) * dt);
            var before = c.pos;
            if (c.speed > 0f) Push(c, G.Dir(c.heading) * (c.speed * dt));

            // nobody stands inside anybody
            for (int i = 0; i < minds.Length; i++)
            {
                var o = minds[i]; if (o == c || o.pack == null || o.dead) continue;
                var apart = G.Flat(c.pos - o.pos); float gap = apart.magnitude;
                if (gap < 1f) Push(c, (gap > 0.01f ? apart / gap : G.Dir(c.view.Slot * 51f)) * Mathf.Min(1f - gap, 1.6f * dt));
            }
            for (int i = 0; i < preys.Count; i++)
            {
                if (preys[i].body == null || !preys[i].alive || Mathf.Abs(preys[i].pos.y - c.pos.y) > 1.8f) continue;
                var apart = G.Flat(c.pos - preys[i].pos); float gap = apart.magnitude;
                if (gap < 0.85f) Push(c, (gap > 0.01f ? apart / gap : -G.Dir(c.heading)) * Mathf.Min(0.85f - gap, 6f * dt));
            }
            c.view.transform.SetPositionAndRotation(c.pos, Quaternion.Euler(0f, c.heading, 0f));

            if (now >= c.lookBack)
            {
                c.lookBack = now + 0.5f;
                c.stuck = going && G.Flat(c.pos - c.before).magnitude < 0.15f ? c.stuck + 0.5f : Mathf.Max(0f, c.stuck - 1f);
                c.before = c.pos;
            }
        }

        void Push(Mind c, Vector3 by)
        {
            var q = c.pos + by;
            if (ground.Snap(ref q)) c.pos = q;
            else if (ground.Snap(ref c.pos)) c.speed = 0f;                                  // never into the water or off a cliff
            else c.pos = q;                                                                  // it was already where it should not be: let it out
        }
    }
}
