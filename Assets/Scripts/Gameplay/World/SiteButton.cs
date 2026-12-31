using UnityEngine;
using UnityEngine.EventSystems;

namespace Wilds.Gameplay
{
    // Capture the site shown on the HUD at touch-down. A hold cannot move to a
    // different site or turn the final contribution into an ignition.
    internal sealed class SiteButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        internal TouchUI Hud;
        internal UnityEngine.UI.Image Ring;
        bool Cancel => Ring != null;
        const float RemoveDelay = 0.6f;
        BuildSiteState held;
        long revision;
        int pointer;
        float next;

        public void OnPointerDown(PointerEventData e)
        {
            if (held != null || e.button != PointerEventData.InputButton.Left) return;
            var site = Hud.ShownSite;
            if (site == null || site != Hud.build.Focus || site.Revision != Hud.ShownRevision) return;
            if (Cancel && Hud.ConfirmingRemoval)
            {
                Hud.build.CancelSite(site, site.Revision);
                return;
            }
            if (!Cancel && !Hud.build.Use(site, site.Revision)) return;
            held = site;
            revision = site.Revision;
            pointer = e.pointerId;
            next = Time.time + (Cancel ? RemoveDelay : 0.35f);
        }

        void Update()
        {
            if (held == null) return;
            if (held != Hud.build.Focus || held.Revision != revision) { StopHold(); return; }
            if (Cancel) Ring.fillAmount = 1f - (next - Time.time) / RemoveDelay;
            if (Time.time < next) return;
            if (Cancel)
            {
                if (held.Status == BuildStatus.Partial) Hud.AskRemoval();
                else Hud.build.CancelSite(held, revision);
                StopHold();
                return;
            }
            if (!Hud.build.Use(held, revision)) { StopHold(); return; }
            revision = held.Revision;
            next = Time.time + 0.2f;
        }

        void StopHold()
        {
            held = null;
            if (Cancel) Ring.fillAmount = 0;
        }

        public void OnPointerUp(PointerEventData e) { if (e.pointerId == pointer) StopHold(); }
        public void OnPointerExit(PointerEventData e) => OnPointerUp(e);
        void OnDisable() => StopHold();
    }
}
