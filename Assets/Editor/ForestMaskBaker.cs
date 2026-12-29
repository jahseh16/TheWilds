using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Bakes, per terrain, a 512 px mask of where the tree crowns are (from TreeField's positions) and assigns it to the
    /// terrain material (_WildsForestMask, read by WildsTerrainLitPasses.hlsl). Run it again after placing trees. Felled
    /// trees keep their shade: the mask is static. The terrains and the tree list are only read.
    /// </summary>
    public static class ForestMaskBaker
    {
        const int Res = 512;
        const string Dir = "Assets/Art/Generated";

        [MenuItem("Wilds/Máscara de bosque (sombra bajo las copas)")]
        public static void Bake() => Bake(null);

        /// <summary>Bakes the mask of one terrain (null = every active one).</summary>
        public static void Bake(Terrain only)
        {
            var field = Object.FindAnyObjectByType<TreeField>();
            var data = field.data;
            foreach (var terrain in Terrain.activeTerrains)
            {
                if (only != null && terrain != only) continue;
                Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
                var m = new float[Res * Res];
                float texelX = size.x / Res, texelZ = size.z / Res;
                int stamped = 0;
                for (int i = 0; i < data.positions.Length; i++)
                {
                    float radius = CrownRadius(field.kinds[data.kind[i]].name) * data.scale[i];
                    if (radius <= 0f) continue;
                    float cx = data.positions[i].x - origin.x, cz = data.positions[i].z - origin.z;
                    if (cx < -radius || cz < -radius || cx > size.x + radius || cz > size.z + radius) continue;
                    stamped++;
                    int x0 = Mathf.Max(0, (int)((cx - radius) / texelX)), x1 = Mathf.Min(Res - 1, (int)((cx + radius) / texelX));
                    int z0 = Mathf.Max(0, (int)((cz - radius) / texelZ)), z1 = Mathf.Min(Res - 1, (int)((cz + radius) / texelZ));
                    for (int z = z0; z <= z1; z++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float dx = (x + 0.5f) * texelX - cx, dz = (z + 0.5f) * texelZ - cz;
                            float d = Mathf.Sqrt(dx * dx + dz * dz) / radius;
                            if (d >= 1f) continue;
                            float a = 0.7f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d)));
                            m[z * Res + x] += a * (1f - m[z * Res + x]);
                        }
                }
                var bytes = new byte[Res * Res];
                for (int z = 0; z < Res; z++)
                    for (int x = 0; x < Res; x++)
                    {
                        float sum = 0f;
                        for (int j = -1; j <= 1; j++)
                            for (int k = -1; k <= 1; k++)
                                sum += m[Mathf.Clamp(z + j, 0, Res - 1) * Res + Mathf.Clamp(x + k, 0, Res - 1)];
                        bytes[z * Res + x] = (byte)Mathf.RoundToInt(Mathf.Clamp01(sum / 9f) * 255f);
                    }

                // a terrain with a river also gets its wetness, in green (the same fetch in the shader)
                var wet = ValleyWetSoil.Wetness(terrain, Res);
                var tex = new Texture2D(Res, Res, wet != null ? TextureFormat.RG16 : TextureFormat.R8, true, true) { name = "ForestMask_" + terrain.name, wrapMode = TextureWrapMode.Clamp };
                if (wet != null)
                {
                    var rg = new byte[bytes.Length * 2];
                    for (int i = 0; i < bytes.Length; i++) { rg[2 * i] = bytes[i]; rg[2 * i + 1] = wet[i]; }
                    tex.SetPixelData(rg, 0);
                }
                else tex.SetPixelData(bytes, 0);
                tex.Apply(true, false);
                string path = Dir + "/" + tex.name + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (saved == null) { AssetDatabase.CreateAsset(tex, path); saved = tex; }
                else { EditorUtility.CopySerialized(tex, saved); Object.DestroyImmediate(tex); }
                terrain.materialTemplate.SetTexture("_WildsForestMask", saved);
                EditorUtility.SetDirty(terrain.materialTemplate);
                Debug.Log("Wilds: forest mask of " + terrain.name + " from " + stamped + " trees -> " + path);
            }
            AssetDatabase.SaveAssets();
        }

        static float CrownRadius(string kind)
        {
            if (kind == "Abeto_Brote") return 1.2f;
            if (kind == "Abeto_C") return 2.2f;
            if (kind.StartsWith("Abeto")) return 3.4f;
            if (kind.StartsWith("Beech")) return 5f;
            if (kind.StartsWith("Pine")) return 4f;
            if (kind.StartsWith("Spruce")) return 3.8f;
            if (kind.StartsWith("Sap")) return 1.6f;
            return 1.2f;   // bushes
        }
    }
}
