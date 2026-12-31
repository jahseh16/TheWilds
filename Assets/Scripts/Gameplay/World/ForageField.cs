using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.Gameplay
{
    // The scene owns the meshes and materials. Only nearby cells need draw lists.
    // All quantities and removals belong to this session, including returned materials.
    internal sealed partial class ForageField
    {
        internal sealed class Node
        {
            public Vector3 Position;
            public HarvestStock Stock;
            public string Label;
            public TreeField Tree;
            public CoverField Cover;
            public int Index;
            public Batch Visual;
            public Matrix4x4 Matrix;
        }

        internal sealed class Batch
        {
            readonly Mesh mesh;
            readonly Material[] materials;
            readonly List<Matrix4x4> matrices = new List<Matrix4x4>(96);
            public Batch(Mesh mesh, params Material[] materials)
            {
                this.mesh = mesh;
                this.materials = materials;
            }

            public void Add(Matrix4x4 matrix) => matrices.Add(matrix);

            public void Draw()
            {
                if (matrices.Count == 0) return;
                for (int part = 0; part < mesh.subMeshCount && part < materials.Length; part++)
                {
                    var rp = new RenderParams(materials[part]) { shadowCastingMode = ShadowCastingMode.Off };
                    for (int i = 0; i < matrices.Count; i += 511)
                        Graphics.RenderMeshInstanced(rp, mesh, part, matrices, Mathf.Min(511, matrices.Count - i), i);
                }
                matrices.Clear();
            }
        }

        readonly Dictionary<Vector2Int, List<Node>> cells = new Dictionary<Vector2Int, List<Node>>();
        readonly HashSet<Vector2Int> seeded = new HashSet<Vector2Int>();
        readonly GroundProbe ground;
        Vector2Int? readyCenter;
        Batch wood, rock, bush, leaves;

        readonly BuildSystem world;
        internal InventoryState Pack => world.inventory.State;

        public ForageField(GroundProbe ground, BuildSystem world)
        {
            this.ground = ground;
            this.world = world;
            var trees = Object.FindFirstObjectByType<TreeField>();
            if (trees != null && trees.data != null)
            {
                trees.Forage = this;
                foreach (var kind in trees.kinds)
                {
                    if (kind.nearPrefab == null) continue;
                    var node = kind.nearPrefab.GetComponentInChildren<ResourceNode>(true);
                    if (node == null || node.dropPrefab == null) continue;
                    var filter = node.dropPrefab.GetComponentInChildren<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    wood = new Batch(filter.sharedMesh, filter.GetComponent<MeshRenderer>().sharedMaterials);
                    break;
                }
                for (int i = 0; i < trees.data.positions.Length; i++)
                {
                    var kind = trees.kinds[trees.data.kind[i]];
                    if (kind.nearPrefab == null && kind.name.StartsWith("Bush", System.StringComparison.Ordinal))
                        Add(new Node { Position = trees.data.positions[i], Tree = trees, Index = i,
                            Stock = HarvestStock.Bush(), Label = "Arbusto" });
                }
            }
            foreach (var field in Object.FindObjectsByType<CoverField>(FindObjectsSortMode.None))
            {
                if (field.data == null) continue;
                var types = new string[field.kinds.Length];
                for (int k = 0; k < types.Length; k++)
                {
                    var kind = field.kinds[k];
                    if (kind.mesh == null || kind.material == null) continue;
                    switch (kind.name)
                    {
                        case "piedra_a": case "piedra_b":
                            rock = new Batch(kind.mesh, kind.material);
                            types[k] = "Piedra";
                            break;
                        case "shrub_01": case "brush_01":
                            if (kind.name == "shrub_01") bush = new Batch(kind.mesh, kind.material);
                            types[k] = "Arbusto";
                            break;
                        case "LeavesMixed": leaves = new Batch(kind.mesh, kind.material); break;
                    }
                }
                for (int i = 0; i < field.data.positions.Length; i++)
                {
                    var label = types[field.data.kind[i]];
                    if (label == null) continue;
                    Add(new Node { Position = field.data.positions[i], Cover = field, Index = i, Label = label,
                        Stock = label == "Piedra" ? Stack(ItemId.Stone) : HarvestStock.Bush() });
                }
            }
            if (wood == null || rock == null || bush == null || leaves == null)
                Debug.LogWarning("ForageField: missing pickup meshes in the active scene.");
        }

        static HarvestStock Stack(ItemId item) => new HarvestStock(new ItemAmount(item));

        void Add(Node node)
        {
            var key = GroundProbe.Cell(node.Position);
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<Node>();
            list.Add(node);
        }

        // Populate from the player out, with at most twelve terrain probes per
        // frame even after a teleport. Never seed a harvested cell twice.
        void PrepareCells(Vector2Int center)
        {
            if (readyCenter == center) return;
            readyCenter = null;
            int budget = 2;
            for (int radius = 0; radius <= 2; radius++)
            for (int z = -radius; z <= radius; z++)
            for (int x = -radius; x <= radius; x++)
            {
                if (Mathf.Abs(z) != radius && Mathf.Abs(x) != radius) continue;
                var cell = center + new Vector2Int(x, z);
                if (!seeded.Add(cell)) continue;
                Scatter(cell);
                if (--budget == 0) return;
            }
            readyCenter = center;
        }

        void Scatter(Vector2Int cell)
        {
            var random = new System.Random(unchecked(cell.x * 73856093 ^ cell.y * 19349663 ^ 610));
            // Separate jittered slots prevent a shrub from hiding both loose sticks.
            for (int slot = 0; slot < 6; slot++)
            {
                var p = new Vector3(cell.x * 16 + (slot % 3 + 0.2f + (float)random.NextDouble() * 0.6f) * (16f / 3),
                    0, cell.y * 16 + (slot / 3 + 0.15f + (float)random.NextDouble() * 0.7f) * 8);
                if (!ground.Sample(ref p, out var normal, out bool wet) || wet || normal.y < 0.82f) continue;
                if (Physics.CheckSphere(p + Vector3.up * 0.3f, 0.18f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)) continue;
                if (slot == 2 || slot == 3)
                {
                    if (bush != null) Add(new Node { Position = p, Visual = bush, Label = "Arbusto",
                        Stock = HarvestStock.Bush(), Matrix = Matrix4x4.TRS(p, Quaternion.Euler(0, p.x * 53, 0), Vector3.one * 0.47f) });
                }
                else if (slot == 1 || slot == 5)
                {
                    if (rock != null) Loose(p, normal, new ItemAmount(ItemId.Stone));
                }
                else if (wood != null) Loose(p, normal, new ItemAmount(ItemId.Stick));
            }
        }

        void Loose(Vector3 p, Vector3 normal, ItemAmount amount)
        {
            Batch visual;
            string label;
            Vector3 scale;
            float lift;
            switch (amount.Item)
            {
                case ItemId.Stone: visual = rock; label = "Piedra"; scale = Vector3.one * 0.25f; lift = 0; break;
                case ItemId.Stick: visual = wood; label = "Rama"; scale = new Vector3(0.57f, 0.105f, 0.105f); lift = 0.045f; break;
                case ItemId.Sap: visual = wood; label = "Savia"; scale = new Vector3(0.15f, 0.22f, 0.22f); lift = 0.07f; break;
                case ItemId.Leaf: visual = leaves; label = "Hojas"; scale = Vector3.one * 0.5f; lift = 0.025f; break;
                case ItemId.Log: visual = wood; label = "Tronco"; scale = Vector3.one; lift = 0.28f; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(amount));
            }
            var rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, p.z * 73, 0);
            Add(new Node { Position = p, Visual = visual, Stock = new HarvestStock(amount), Label = label,
                Matrix = Matrix4x4.TRS(p + normal * lift, rotation, scale) });
        }

        public void Drop(Vector3 position, ItemAmount[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var p = position + Vector3.right * (i * 0.45f);
                if (!ground.Sample(ref p, out var normal, out bool wet) || wet)
                {
                    p = position;
                    normal = Vector3.up;
                }
                Loose(p, normal, items[i]);
            }
        }

        public void Draw(Vector3 player)
        {
            var center = GroundProbe.Cell(player);
            PrepareCells(center);
            for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
            {
                var key = center + new Vector2Int(x, z);
                if (!cells.TryGetValue(key, out var list)) continue;
                foreach (var node in list)
                    if (node.Visual != null && (node.Position - player).sqrMagnitude < 28f * 28f)
                        node.Visual.Add(node.Matrix);
            }
            DrawShoulders();
            wood?.Draw();
            bush?.Draw();
            rock?.Draw();
            leaves?.Draw();
        }

        public Node Nearest(Vector3 player, Vector3 forward, InventoryState pack, ref float score)
        {
            var center = GroundProbe.Cell(player);
            Node best = null;
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
            {
                if (!cells.TryGetValue(center + new Vector2Int(x, z), out var list)) continue;
                foreach (var node in list)
                {
                    var delta = node.Position - player;
                    if (delta.sqrMagnitude > 2.6f * 2.6f) continue;
                    float rank = delta.sqrMagnitude - Vector3.Dot(forward, delta.normalized);
                    if (!node.Stock.CanCollect(pack)) rank += 10f;
                    if (rank >= score || !GroundProbe.Visible(player, node.Position)) continue;
                    score = rank;
                    best = node;
                }
            }
            return best;
        }

        public bool Collect(Node node, InventoryState pack)
        {
            if (!node.Stock.Collect(pack)) return false;
            if (node.Stock.Empty)
            {
                if (node.Tree != null) node.Tree.RemoveBush(node.Index);
                if (node.Cover != null) node.Cover.RemoveResource(node.Index);
                cells[GroundProbe.Cell(node.Position)].Remove(node);
            }
            return true;
        }
    }
}
