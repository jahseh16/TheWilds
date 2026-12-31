using UnityEngine;

namespace Wilds.Gameplay
{
    internal sealed partial class ForageField
    {
        // The existing LogCut mesh is 1.7 m long along local X, radius 0.32 m.
        static readonly Vector3 LogScale = new Vector3(1, 0.68f, 0.68f);
        const float LogRadius = 0.22f;

        void DrawShoulders()
        {
            int count = Pack.Shoulders.Logs;
            if (count == 0 || wood == null || world.player == null || !world.player.gameObject.activeInHierarchy) return;
            var body = world.player;
            var rot = body.rotation * Quaternion.Euler(0, 90, 0);
            bool first = world.rig != null && world.rig.FirstPerson;
            for (int i = 0; i < count; i++)
            {
                float side = i == 0 ? 1 : -1;
                var local = new Vector3(side * 0.41f, first ? 1.26f : 1.62f, first ? 0.12f : -0.06f);
                wood.Add(Matrix4x4.TRS(body.position + body.rotation * local, rot, LogScale));
            }
        }

        void PlaceLog(Vector3 p, Vector3 normal, Vector3 axis)
        {
            var rotation = Quaternion.LookRotation(Vector3.Cross(axis, normal), normal);
            Add(new Node { Position = p, Visual = wood, Stock = Stack(ItemId.Log), Label = "Tronco",
                Matrix = Matrix4x4.TRS(p + normal * LogRadius, rotation, LogScale) });
        }

        internal void LandTree(TreeHarvest harvest, Vector3 foot, Vector3 axis)
        {
            int logs = harvest.Land(Pack, out int leavesLeft, out int sapLeft);
            if (logs == 0) return;
            var side = Vector3.Cross(Vector3.up, axis);
            for (int i = 0; i < logs; i++)
            {
                var p = foot + axis * (1.6f + 1.9f * i);
                if (!ground.Sample(ref p, out var normal, out bool wet) || wet)
                {
                    // Keep the rewards accessible when the crown falls into water.
                    p = foot + side * (1.3f + i * 0.55f);
                    if (!ground.Sample(ref p, out normal, out wet) || wet)
                    {
                        p = foot - axis * 1.35f + side * ((i - 2) * 0.5f);
                        ground.Sample(ref p, out normal, out _);
                    }
                }
                PlaceLog(p, normal, axis);
            }
            if (leavesLeft > 0) Drop(foot + side, new[] { new ItemAmount(ItemId.Leaf, leavesLeft) });
            if (sapLeft > 0) Drop(foot - side, new[] { new ItemAmount(ItemId.Sap, sapLeft) });
            world.inventory.NotifyChanged();
        }

        internal bool TryDropLog()
        {
            if (wood == null || !Pack.Shoulders.IsLoaded || world.player == null) return false;
            var origin = world.player.position;
            var yaw = world.rig != null ? Quaternion.Euler(0, world.rig.Yaw, 0) : world.player.rotation;
            var forward = yaw * Vector3.forward;
            var axis = yaw * Vector3.right;
            for (int i = 0; i < 3; i++)
            {
                var p = origin + forward * (1.35f + i * 0.54f);
                if (!ground.Sample(ref p, out var normal, out bool wet) || wet || normal.y < 0.85f ||
                    Mathf.Abs(p.y - origin.y) > 1f || !Supported(p, normal, axis) || !Supported(p, normal, -axis)) continue;
                var center = p + normal * (LogRadius + 0.04f);
                var half = new Vector3(0.85f, LogRadius, LogRadius);
                var rot = Quaternion.FromToRotation(Vector3.up, normal) * yaw;
                var start = origin + Vector3.up * 1.1f + forward * 0.65f;
                if (!GroundProbe.Visible(origin, center) ||
                    Physics.CheckBox(start, half, yaw, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    Physics.CheckBox(center, half, rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    Physics.BoxCast(start, half, forward, out _, yaw,
                        0.7f + i * 0.54f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    OverlapsLog(p, axis)) continue;
                if (!Pack.Shoulders.TryRelease()) return false;
                PlaceLog(p, normal, axis);
                world.inventory.NotifyChanged();
                return true;
            }
            return false;
        }

        bool Supported(Vector3 center, Vector3 normal, Vector3 axis)
        {
            var end = center + 0.8f * axis;
            return ground.Sample(ref end, out _, out bool wet) && !wet &&
                Mathf.Abs(Vector3.Dot(normal, end - center)) < 0.16f;
        }

        bool OverlapsLog(Vector3 p, Vector3 axis)
        {
            var cell = GroundProbe.Cell(p);
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
            {
                if (!cells.TryGetValue(cell + new Vector2Int(x, z), out var list)) continue;
                foreach (var node in list)
                {
                    if (node.Stock.Item != ItemId.Log) continue;
                    var delta = node.Position - p;
                    float along = Mathf.Clamp(Vector3.Dot(delta, axis), -0.85f, 0.85f);
                    var otherAxis = node.Matrix.MultiplyVector(Vector3.right);
                    float other = Mathf.Clamp(Vector3.Dot(axis * along - delta, otherAxis), -0.85f, 0.85f);
                    if ((delta + otherAxis * other - axis * along).sqrMagnitude < 0.46f * 0.46f) return true;
                }
            }
            return false;
        }
    }
}
