using System;

namespace Wilds.Gameplay
{
    public sealed class Blueprint
    {
        public string Id { get; }
        public ItemSet Cost { get; }
        public float MaxSlopeDegrees { get; }
        public float MaxHeightDifference { get; }

        public Blueprint(string id, float maxSlopeDegrees, float maxHeightDifference, params ItemAmount[] cost)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException(nameof(id));
            if (!(maxSlopeDegrees >= 0 && maxSlopeDegrees <= 90)) throw new ArgumentOutOfRangeException(nameof(maxSlopeDegrees));
            if (!(maxHeightDifference >= 0 && maxHeightDifference < float.PositiveInfinity))
                throw new ArgumentOutOfRangeException(nameof(maxHeightDifference));
            Id = id;
            MaxSlopeDegrees = maxSlopeDegrees;
            MaxHeightDifference = maxHeightDifference;
            Cost = new ItemSet(cost);
        }
    }

    // Supplied by the world adapter from the center, corners and any required anchors.
    // The default sample fails closed, including when the terrain query misses.
    public readonly struct PlacementSample
    {
        public readonly float Distance, SteepestSlope, HeightDifference;
        public readonly bool Supported, InWater, Obstructed, BlocksDoor;

        public PlacementSample(float distance, float steepestSlope, float heightDifference,
            bool supported, bool inWater, bool obstructed, bool blocksDoor)
        {
            Distance = distance;
            SteepestSlope = steepestSlope;
            HeightDifference = heightDifference;
            Supported = supported;
            InWater = inWater;
            Obstructed = obstructed;
            BlocksDoor = blocksDoor;
        }
    }

    public enum PlacementResult { Unsupported, OutOfRange, Water, Obstacle, Door, Slope, Height, Reserved, Valid }

    public static class PlacementRules
    {
        public static PlacementResult Check(Blueprint plan, PlacementSample sample)
        {
            if (!sample.Supported) return PlacementResult.Unsupported;
            if (!(sample.Distance >= 2f && sample.Distance <= 4f)) return PlacementResult.OutOfRange;
            if (sample.InWater) return PlacementResult.Water;
            if (sample.Obstructed) return PlacementResult.Obstacle;
            if (sample.BlocksDoor) return PlacementResult.Door;
            if (!(sample.SteepestSlope >= 0 && sample.SteepestSlope <= plan.MaxSlopeDegrees))
                return PlacementResult.Slope;
            if (!(sample.HeightDifference >= 0 && sample.HeightDifference <= plan.MaxHeightDifference))
                return PlacementResult.Height;
            return PlacementResult.Valid;
        }

        public static bool ShouldSnap(float distance, bool alreadySnapped, bool compatible, bool enabled)
        {
            return enabled && compatible && distance >= 0f && (alreadySnapped ? distance <= 0.5f : distance < 0.35f);
        }
    }
}
