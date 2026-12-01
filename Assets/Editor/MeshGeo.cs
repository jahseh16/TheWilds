using System.Collections.Generic;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>Small mesh builder: positions, normals, uvs, colour (r = AO, a = wind sway) and several submeshes.</summary>
    public class MeshGeo
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<Vector4> t = new List<Vector4>();     // optional tangents (all vertices or none)
        public readonly List<int>[] tris;
        public int Count => v.Count;

        public MeshGeo(int submeshes) { tris = new List<int>[submeshes]; for (int i = 0; i < submeshes; i++) tris[i] = new List<int>(); }

        public int Vtx(Vector3 p, Vector3 nrm, Vector2 u, float ao, float sway)
        {
            v.Add(p); n.Add(nrm.normalized); uv.Add(u); c.Add(new Color(ao, ao, ao, sway));
            return v.Count - 1;
        }

        /// <summary>Vertex with a separate tint-variation value in the colour's green channel (Wilds/Vegetation _TintVar).</summary>
        public int Vtx(Vector3 p, Vector3 nrm, Vector2 u, float ao, float sway, float tint)
        {
            v.Add(p); n.Add(nrm.normalized); uv.Add(u); c.Add(new Color(ao, tint, ao, sway));
            return v.Count - 1;
        }

        /// <summary>Vertex with a tangent (Wilds/Vegetation solid grass: xyz = half-width side vector, w = edge side).</summary>
        public int Vtx(Vector3 p, Vector3 nrm, Vector2 u, float ao, float sway, Vector4 tangent)
        {
            v.Add(p); n.Add(nrm.normalized); uv.Add(u); c.Add(new Color(ao, ao, ao, sway)); t.Add(tangent);
            return v.Count - 1;
        }

        public void Tri(int sub, int a, int b, int d) { tris[sub].Add(a); tris[sub].Add(b); tris[sub].Add(d); }

        public int Triangles { get { int t = 0; foreach (var l in tris) t += l.Count / 3; return t; } }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c);
            if (t.Count == v.Count) m.SetTangents(t);
            m.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
            m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>Deterministic small random generator (same tree every build).</summary>
    public class Rng
    {
        uint s;
        public Rng(int seed) { s = (uint)seed * 2654435761u + 1u; }
        public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFF) / 16777216f; }
        public float Range(float a, float b) { return a + (b - a) * Next(); }
    }
}
