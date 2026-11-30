using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Reads the survivor avatar file ("TWAV" v1: joints, skinned vertices with colours, triangles, clips baked as one rigid
    /// transform per joint per frame) and turns it into a SkinnedMeshRenderer prefab with legacy AnimationClips.
    /// The file is right-handed (+Y up, facing -Z); Unity is left-handed, so Z is mirrored (the model then faces +Z = forward).
    /// A pose maps the bind pose straight to the animated pose in model space, so every bone sits directly under the
    /// model with an identity bind pose.
    /// </summary>
    public static class AvatarImporter
    {
        public static GameObject Import(string binPath, string outDir, Material mat)
        {
            Directory.CreateDirectory(outDir);
            var b = new BinaryReader(new MemoryStream(File.ReadAllBytes(binPath)));
            if (Encoding.ASCII.GetString(b.ReadBytes(4)) != "TWAV") throw new IOException("not an avatar file");
            if (b.ReadUInt16() != 1) throw new IOException("unsupported avatar version");
            int nj = b.ReadUInt16();
            var names = new string[nj];
            for (int i = 0; i < nj; i++) { names[i] = Str(b); b.ReadSingle(); b.ReadSingle(); b.ReadSingle(); }

            int nv = b.ReadInt32();
            var pos = new Vector3[nv]; var nrm = new Vector3[nv]; var col = new Color32[nv]; var bw = new BoneWeight[nv];
            for (int v = 0; v < nv; v++)
            {
                pos[v] = new Vector3(b.ReadSingle(), b.ReadSingle(), -b.ReadSingle());
                nrm[v] = new Vector3(b.ReadSingle(), b.ReadSingle(), -b.ReadSingle());
                col[v] = new Color32(b.ReadByte(), b.ReadByte(), b.ReadByte(), b.ReadByte());
                int j0 = b.ReadByte(), j1 = b.ReadByte(), j2 = b.ReadByte(), j3 = b.ReadByte();
                float w0 = b.ReadSingle(), w1 = b.ReadSingle(), w2 = b.ReadSingle(), w3 = b.ReadSingle();
                float s = Mathf.Max(1e-6f, w0 + w1 + w2 + w3);
                bw[v] = new BoneWeight { boneIndex0 = j0, boneIndex1 = j1, boneIndex2 = j2, boneIndex3 = j3, weight0 = w0 / s, weight1 = w1 / s, weight2 = w2 / s, weight3 = w3 / s };
            }
            int ni = b.ReadInt32();
            var idx = new int[ni];
            for (int i = 0; i < ni; i += 3) { idx[i] = b.ReadUInt16(); idx[i + 2] = b.ReadUInt16(); idx[i + 1] = b.ReadUInt16(); } // mirrored: flip winding

            var mesh = new Mesh { name = "Survivor" };
            mesh.vertices = pos; mesh.normals = nrm; mesh.colors32 = col; mesh.triangles = idx; mesh.boneWeights = bw;
            var bind = new Matrix4x4[nj]; for (int i = 0; i < nj; i++) bind[i] = Matrix4x4.identity;
            mesh.bindposes = bind;
            mesh.RecalculateBounds();
            Save(mesh, outDir + "/Survivor.mesh.asset");

            var clips = new List<AnimationClip>();
            int nc = b.ReadByte();
            for (int c = 0; c < nc; c++)
            {
                string cname = Str(b);
                float fps = b.ReadSingle(); bool loop = b.ReadByte() != 0; int frames = b.ReadUInt16();
                var clip = new AnimationClip { name = cname, legacy = true, frameRate = fps, wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever };
                var curves = new AnimationCurve[nj, 7];
                for (int j = 0; j < nj; j++) for (int k = 0; k < 7; k++) curves[j, k] = new AnimationCurve();
                var prevQ = new Quaternion[nj];
                for (int f = 0; f < frames; f++)
                {
                    float time = f / fps;
                    for (int j = 0; j < nj; j++)
                    {
                        var q = new Quaternion(-b.ReadSingle(), -b.ReadSingle(), b.ReadSingle(), b.ReadSingle());   // z-mirror
                        var t = new Vector3(b.ReadSingle(), b.ReadSingle(), -b.ReadSingle());
                        if (f > 0 && Quaternion.Dot(prevQ[j], q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);   // keep the curve continuous
                        prevQ[j] = q;
                        curves[j, 0].AddKey(time, t.x); curves[j, 1].AddKey(time, t.y); curves[j, 2].AddKey(time, t.z);
                        curves[j, 3].AddKey(time, q.x); curves[j, 4].AddKey(time, q.y); curves[j, 5].AddKey(time, q.z); curves[j, 6].AddKey(time, q.w);
                    }
                }
                if (loop) // close the loop: the last frame blends back into the first
                    for (int j = 0; j < nj; j++) for (int k = 0; k < 7; k++) curves[j, k].AddKey(frames / fps, curves[j, k].keys[0].value);
                string[] props = { "localPosition.x", "localPosition.y", "localPosition.z", "localRotation.x", "localRotation.y", "localRotation.z", "localRotation.w" };
                for (int j = 0; j < nj; j++) for (int k = 0; k < 7; k++) clip.SetCurve("Bones/" + names[j], typeof(Transform), props[k], curves[j, k]);
                clip.EnsureQuaternionContinuity();
                Save(clip, outDir + "/" + cname + ".anim");
                clips.Add(AssetDatabase.LoadAssetAtPath<AnimationClip>(outDir + "/" + cname + ".anim"));
            }

            // prefab: Survivor -> Model (SkinnedMeshRenderer + Animation) -> Bones/<joint>
            var root = new GameObject("Survivor");
            var model = new GameObject("Model"); model.transform.SetParent(root.transform, false);
            var bonesRoot = new GameObject("Bones"); bonesRoot.transform.SetParent(model.transform, false);
            var bones = new Transform[nj];
            for (int j = 0; j < nj; j++) { var go = new GameObject(names[j]); go.transform.SetParent(bonesRoot.transform, false); bones[j] = go.transform; }
            var smr = model.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(outDir + "/Survivor.mesh.asset");
            smr.bones = bones; smr.rootBone = model.transform; smr.sharedMaterial = mat; smr.quality = SkinQuality.Bone4;
            smr.localBounds = new Bounds(new Vector3(0, 1, 0), new Vector3(2.4f, 2.4f, 2.4f));
            var anim = model.AddComponent<Animation>();
            foreach (var c in clips) anim.AddClip(c, c.name);
            anim.clip = clips.Find(c => c.name == "idle");
            anim.playAutomatically = true;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Survivor.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static string Str(BinaryReader b) { int n = b.ReadByte(); return Encoding.UTF8.GetString(b.ReadBytes(n)); }

        static void Save(Object o, string path) { AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(o, path); }
    }
}
