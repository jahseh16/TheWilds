using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds
{
    internal static class HandFlame
    {
        // Same 15 x 4 flipbook as the campfire. Keep one reusable effect per hand.
        internal static Transform Create(Transform owner, Material material, bool small, bool local)
        {
            var go = new GameObject(small ? "Wick flame" : "Torch flame");
            go.SetActive(false);
            go.transform.SetParent(owner, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.maxParticles = small ? 2 : 5;
            main.startSpeed = 0;
            main.startLifetime = 1;
            main.startSize3D = true;
            main.startSizeX = small ? .023f : .18f;
            main.startSizeY = small ? .045f : .39f;
            main.prewarm = true;
            var shape = ps.shape;
            shape.enabled = false;
            var emission = ps.emission;
            emission.rateOverTime = main.maxParticles;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 15;
            sheet.numTilesY = 4;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0, .99f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, 1));
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.VerticalBillboard;
            renderer.pivot = new Vector3(0, .36f, 0);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (local)
            {
                var source = new GameObject("Glow");
                source.transform.SetParent(go.transform, false);
                source.transform.localPosition = Vector3.up * (small ? .085f : .13f);
                var lamp = source.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.shadows = LightShadows.None;
                lamp.color = new Color(1, .54f, .18f);
                lamp.intensity = small ? .025f : .54f;
                lamp.range = small ? 1.6f : 5.5f;
                var flicker = source.AddComponent<FireFlicker>();
                flicker.portable = true;
                flicker.silent = small;
                flicker.shaderGain = small ? .09f : .35f;
                flicker.flickerAmount = .12f;
            }
            return go.transform;
        }
    }
}
