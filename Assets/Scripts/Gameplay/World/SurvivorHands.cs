using UnityEngine;
using UnityEngine.Rendering;
using Wilds.Gameplay;

namespace Wilds
{
    // After CameraRig and FootGrounding. Models are created on demand and reused.
    [DefaultExecutionOrder(160)]
    public sealed class SurvivorHands : MonoBehaviour
    {
        const int Axe = 1, Spear = 2, Torch = 3, Lighter = 6;
        const byte LeftLit = 8, RightLit = 16;
        readonly Transform[] models = new Transform[7], sockets = new Transform[7];
        AvatarAnimator avatar;
        NetworkPlayer network;
        ISurvivorLife life;
        HandEffects effects;
        SurvivorGrip left, right;
        Transform wick, blaze;
        byte shown;

        internal static void Bind(AvatarAnimator avatar, NetworkPlayer network)
        {
            if (avatar == null || avatar.animator == null || !avatar.animator.isHuman) return;
            if (!avatar.TryGetComponent(out SurvivorHands hands)) hands = avatar.gameObject.AddComponent<SurvivorHands>();
            hands.avatar = avatar;
            hands.network = network;
            hands.life = avatar.GetComponent<ISurvivorLife>();
            hands.left = new SurvivorGrip(avatar.animator, true);
            hands.right = new SurvivorGrip(avatar.animator, false);
        }

        byte LocalState()
        {
            var actions = avatar.actions;
            if (actions == null || actions.inventory == null || !actions.enabled) return 0;
            var pack = actions.inventory.State;
            if (pack.Shoulders.IsLoaded || life?.Alive == false || avatar.animator.GetBool(Swim))
            {
                pack.Extinguish();
                return 0;
            }
            if (pack.Burn(Time.deltaTime))
            {
                actions.inventory.NotifyChanged();
                actions.Say("Antorcha agotada");
            }
            if (actions.input != null && actions.input.Crafting) return 0;
            int type = pack.Equipped == ItemId.Torch ? Torch + pack.TorchStage :
                pack.Equipped == ItemId.Spear ? Spear : pack.CanChop ? Axe : 0;
            return (byte)(type | (pack.LighterOn ? LeftLit : 0) | (pack.TorchLit ? RightLit : 0));
        }

        static readonly int Swim = Animator.StringToHash("Swim"), Punch = Animator.StringToHash("Punch"),
            Chop = Animator.StringToHash("Chop"), Swing = Animator.StringToHash("Swing"), Back = Animator.StringToHash("SwingBack");

        void LateUpdate()
        {
            bool remote = network != null && !network.IsOwner;
            byte state = remote ? network.HandState : LocalState();
            if (!remote && network != null) network.PublishHands(state);
            if (shown != state) Show(state, !remote);
            if (state == 0) return;
            var rig = !remote && avatar.controller != null ? avatar.controller.rig : null;
            var view = rig != null && rig.FirstPerson ? rig.transform : null;
            if ((state & LeftLit) != 0)
            {
                if (view == null) left.Hold(transform, models[Lighter], true, false, 0, false);
                else models[Lighter].SetPositionAndRotation(view.TransformPoint(-.147f, -.102f, .35f), view.rotation * Quaternion.Euler(0, -20, 0));
                wick.position = sockets[Lighter].position;
            }
            int type = state & 7;
            if (type < Axe || type > Torch + 2) return;
            var pose = avatar.animator.GetCurrentAnimatorStateInfo(1);
            int hash = pose.shortNameHash;
            bool swing = type == Axe && (hash == Chop || hash == Swing || hash == Back);
            float strike = swing || (type == Spear && hash == Punch) ?
                Mathf.Sin(Mathf.PI * Mathf.Clamp01(pose.normalizedTime * 1.45f)) : 0;
            var item = models[type];
            if (view == null) right.Hold(transform, item, false, type == Spear, strike, swing);
            else
            {
                bool spear = type == Spear;
                item.SetPositionAndRotation(view.TransformPoint(.31f - strike * .14f, -.31f, .65f + strike * .32f),
                    view.rotation * Quaternion.Euler(spear ? 73 + strike * 8 : 24 + strike * 52, -10, 6));
            }
            if ((state & RightLit) != 0) blaze.position = sockets[type].position;
        }

        void Show(byte state, bool local)
        {
            if (effects == null) effects = Resources.Load<HandEffects>("Equipment/HandEffects");
            int type = state & 7;
            for (int i = Axe; i <= Lighter; i++)
            {
                bool visible = i == Lighter ? (state & LeftLit) != 0 : i == type;
                if (visible && models[i] == null) Load(i);
                if (models[i] != null) models[i].gameObject.SetActive(visible);
            }
            if ((state & LeftLit) != 0 && wick == null) wick = HandFlame.Create(transform, effects.flame, true, local);
            if ((state & RightLit) != 0 && blaze == null) blaze = HandFlame.Create(transform, effects.flame, false, local);
            if (wick != null) wick.gameObject.SetActive((state & LeftLit) != 0);
            if (wick != null && local) wick.GetChild(0).gameObject.SetActive((state & RightLit) == 0);
            if (blaze != null) blaze.gameObject.SetActive((state & RightLit) != 0 && type >= Torch && type <= Torch + 2);
            shown = state;
        }

        void Load(int i)
        {
            bool torch = i >= Torch && i < Lighter;
            var prefab = torch ? effects.torchStages[i - Torch] : Resources.Load<GameObject>("Equipment/" +
                (i == Axe ? "StoneAxe" : i == Spear ? "SimpleSpear" : "Lighter"));
            var holder = models[i] = new GameObject("Held " + prefab.name).transform;
            holder.SetParent(transform, false);
            var body = Instantiate(prefab, holder, false);
            if (torch)
            {
                // Keep the approved height, narrow the handle to the width of the palm.
                body.transform.localScale = new Vector3(.64f, 1, .64f);
                body.transform.localPosition = i == Torch + 2 ? new Vector3(.008f, 0, .003f) : new Vector3(.003f, 0, .006f);
            }
            foreach (var r in body.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            foreach (var child in body.GetComponentsInChildren<Transform>())
                if (child.name == "Wick" || child.name.StartsWith("FireSocket")) sockets[i] = child;
        }
    }
}
