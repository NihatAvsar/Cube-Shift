using CubeShift.LevelDesign;
using CubeShift.Tiles;
using UnityEngine;

namespace CubeShift.Player
{
    /// <summary>
    /// A preallocated ring of committed input boundaries plus ONE pending boundary. An unsafe
    /// roll can therefore fail without evicting the oldest valid undo at capacity. Forced
    /// rolls, falls and rewinds never push their own entry.
    /// </summary>
    internal sealed class CubeTurnHistory
    {
        internal struct Pose
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public CubeFaceOrientation Faces;
            public Vector2Int LastDirection;
            public TileBase StandingTile;
            public int Moves;
            public LevelObjective Objectives;
        }

        private sealed class Frame
        {
            public Pose Player;
            public readonly int[] TileStates;
            public Frame(int count) { TileStates = new int[count]; }
        }

        private readonly ReversibleTile[] tiles;
        private readonly int[] initial;
        private readonly Frame[] ring;
        private Frame pending;
        private int next, count;
        private bool hasPending;

        public int Count => count;

        public CubeTurnHistory(ReversibleTile[] tiles, int capacity)
        {
            this.tiles = tiles;
            initial = new int[tiles.Length];
            for (int i = 0; i < tiles.Length; i++)
                if (tiles[i] != null) initial[i] = tiles[i].CaptureTurnState();
            ring = new Frame[Mathf.Max(1, capacity)];
            for (int i = 0; i < ring.Length; i++) ring[i] = new Frame(tiles.Length);
            pending = new Frame(tiles.Length);
        }

        public void Clear()
        {
            next = count = 0; hasPending = false;
            for (int i = 0; i < tiles.Length; i++)
                if (tiles[i] != null) tiles[i].RestoreTurnState(initial[i]);
        }

        public void Begin(Pose pose)
        {
            pending.Player = pose;
            for (int i = 0; i < tiles.Length; i++)
                if (tiles[i] != null) pending.TileStates[i] = tiles[i].CaptureTurnState();
            hasPending = true;
        }

        public void Commit()
        {
            if (!hasPending) return;
            foreach (ReversibleTile tile in tiles)
                if (tile != null) tile.OnPlayerTurnCompleted();
            Frame free = ring[next];
            ring[next] = pending;
            pending = free;
            next = (next + 1) % ring.Length;
            count = Mathf.Min(count + 1, ring.Length);
            hasPending = false;
        }

        public bool TryRestore(bool restorePending, out Pose pose)
        {
            pose = default;
            Frame frame;
            if (restorePending)
            {
                if (!hasPending) return false;
                frame = pending;
                hasPending = false;
            }
            else
            {
                if (hasPending || count == 0) return false;
                next = (next + ring.Length - 1) % ring.Length;
                frame = ring[next];
                count--;
            }
            for (int i = 0; i < tiles.Length; i++)
                if (tiles[i] != null) tiles[i].RestoreTurnState(frame.TileStates[i]);
            pose = frame.Player;
            return true;
        }
    }
}
