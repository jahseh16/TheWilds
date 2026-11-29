using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>Generates low-poly pine meshes (trunk + stacked cone tiers) with two LOD levels.</summary>
    public static class PineGenerator
    {
        class MeshBuilder
        {
            public List<Vector3> v = new List<Vector3>();
            public List<Vector2> uv = new List<Vector2>();
            public List<int> t = new List<int>();
            public int Add(Vector3 p, Vector2 u) { v.Add(p); uv.Add(u); return v.Count - 1; }
            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateNormals(); m.RecalculateBounds();
                return m;
            }
        }

        public static Mesh Trunk(int sides, int segments, float height, float r0, float r1, string name)
        {
            var b = new MeshBuilder();
            for (int s = 0; s <= segments; s++)
            {
                float k = s / (float)segments; float r = Mathf.Lerp(r0, r1, k); float y = k * height;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i / (float)sides * Mathf.PI * 2f;
                    b.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), new Vector2(i / (float)sides * 2f, y / 2f));
                }
            }
            int row = sides + 1;
            for (int s = 0; s < segments; s++)
                for (int i = 0; i < sides; i++)
                {
                    int a = s * row + i, c = (s + 1) * row + i;
                    b.t.AddRange(new[] { a, c, a + 1, a + 1, c, c + 1 });
                }
            return b.ToMesh(name);
        }

        // One crown tier: a ragged cone (alternating ring radius) with a closed underside.
        static void Tier(MeshBuilder b, float baseY, float h, float radius, int spikes, float seed)
        {
            int k = spikes * 2;
            int apex = b.Add(new Vector3(0, baseY + h, 0), new Vector2(0.5f, 1));
            int centre = b.Add(new Vector3(0, baseY, 0), new Vector2(0.5f, 0));
            var ring = new int[k];
            for (int i = 0; i < k; i++)
            {
                float a = i / (float)k * Mathf.PI * 2f;
                float r = radius * ((i % 2 == 0) ? 1f : 0.78f) * (1f + 0.06f * Mathf.Sin(seed + i * 2.3f));
                ring[i] = b.Add(new Vector3(Mathf.Cos(a) * r, baseY + (i % 2 == 0 ? 0f : 0.12f), Mathf.Sin(a) * r), new Vector2(i / (float)k * 2f, 0));
            }
            for (int i = 0; i < k; i++)
            {
                int a = ring[i], c = ring[(i + 1) % k];
                b.t.AddRange(new[] { apex, c, a });          // outer face
                b.t.AddRange(new[] { centre, a, c });        // underside
            }
        }

        public static Mesh Crown(bool lod1, string name)
        {
            var b = new MeshBuilder();
            if (!lod1)
            {
                Tier(b, 1.8f, 2.5f, 1.90f, 7, 0.3f);
                Tier(b, 3.1f, 2.3f, 1.55f, 7, 1.1f);
                Tier(b, 4.4f, 2.1f, 1.20f, 6, 2.0f);
                Tier(b, 5.6f, 1.9f, 0.85f, 6, 3.4f);
            }
            else
            {
                Tier(b, 1.8f, 3.3f, 2.0f, 4, 0.3f);
                Tier(b, 4.2f, 3.3f, 1.4f, 4, 1.7f);
            }
            return b.ToMesh(name);
        }

        public static Texture2D NeedleTexture(string path)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGB24, true);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float streak = Mathf.PerlinNoise(x * 0.35f, y * 0.06f);
                    float speck = Mathf.PerlinNoise(x * 0.9f + 9f, y * 0.9f + 4f);
                    float v = 0.70f + 0.22f * streak + 0.12f * speck;
                    tex.SetPixel(x, y, new Color(0.13f * v, 0.30f * v, 0.17f * v));
                }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
