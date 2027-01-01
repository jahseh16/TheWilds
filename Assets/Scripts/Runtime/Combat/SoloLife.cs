using System.Collections;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The survivor's life when playing alone, where there is no network and PlayerHealth cannot run: the same 100 HP, bar,
    /// flash, death and return to the start. NetworkMenu adds it to the scene's own survivor when a solo game begins.
    /// </summary>
    [DisallowMultipleComponent]
    public class SoloLife : MonoBehaviour, ISurvivorLife
    {
        const float DeathSeconds = 2.5f;

        int hp = LifeHud.Max;
        float nextHeal;
        LifeHud hud;
        PlayerController controller; AvatarAnimator avatar; PlayerActions actions; CharacterController cc;

        public int Current => hp;
        public bool Alive => hp > 0;

        void Awake()
        {
            controller = GetComponent<PlayerController>(); avatar = GetComponent<AvatarAnimator>();
            actions = GetComponent<PlayerActions>(); cc = GetComponent<CharacterController>();
            hud = LifeHud.Create(transform);
        }

        public void Wound(int amount)
        {
            if (amount <= 0 || hp <= 0) return;
            hp = Mathf.Max(0, hp - amount);
            nextHeal = Time.time + LifeHud.HealAfter;
            hud.Show(hp); hud.Flash(hp > 0 ? 0.3f : 0.8f);
            PlayerHealth.TellHurt();
            if (hp > 0) { if (avatar != null) avatar.Hit(); }
            else StartCoroutine(DieAndReturn());
        }

        void Update()
        {
            if (hp <= 0 || hp >= LifeHud.Max || Time.time < nextHeal) return;
            nextHeal = Time.time + LifeHud.HealEvery;
            hud.Show(++hp);
        }

        IEnumerator DieAndReturn()
        {
            if (avatar != null) avatar.Die();
            controller.enabled = false;
            yield return new WaitForSeconds(DeathSeconds);
            var menu = NetworkMenu.Instance;
            if (menu != null)
            {
                cc.enabled = false;
                transform.position = menu.RespawnPoint(0);
                cc.enabled = true;
            }
            controller.enabled = true;
            if (avatar != null) avatar.Revive();
            hp = LifeHud.Max; hud.Show(hp); hud.Flash(0.8f);
            if (actions != null) actions.Say("Has muerto: reapareces en el inicio");
        }
    }
}
