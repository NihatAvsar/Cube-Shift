using System;
using System.Collections.Generic;
using CubeShift.Tiles;

namespace CubeShift.LevelDesign
{
    /// <summary>
    /// Link authored circuits after ALL cells exist. Both LevelBuilder and the managed
    /// campaign replay use this exact wiring, including one-to-many and shared link IDs.
    /// The build may bind a presentation pool; landing callbacks never infer links from names, transforms or physics queries.
    /// </summary>
    internal sealed class LevelCircuitBinder
    {
        private readonly Dictionary<string, List<ButtonTile>> buttons = new();
        private readonly Dictionary<string, List<DoorTile>> doors = new();
        private readonly Dictionary<string, List<PressurePlateTile>> plates = new();
        private readonly Dictionary<string, List<ToggleBridgeTile>> bridges = new();

        public void Register(TileBase tile, LevelTileEntry entry)
        {
            switch (tile)
            {
                case ButtonTile button:
                    button.ConfigureRequiredFace(entry.RequiredFace);
                    Add(buttons, entry.LinkId, button);
                    break;
                case DoorTile door:
                    Add(doors, entry.LinkId, door);
                    break;
                case PressurePlateTile plate:
                    plate.Configure(entry.LinkId, entry.RequiredFace, entry.PlateActivationMode, entry.SingleUse);
                    Add(plates, entry.LinkId, plate);
                    break;
                case ToggleBridgeTile bridge:
                    bridge.Configure(entry.LinkId, entry.StartsActive);
                    Add(bridges, entry.LinkId, bridge);
                    break;
            }
        }

        public void Connect(Action<string> report, CircuitFeedbackView feedback = null)
        {
            Wire(buttons, doors, (button, targets) =>
            {
                button.SetControlledDoors(targets);
                if (feedback != null) { feedback.Bind(button, targets); button.SetCircuitFeedback(feedback); }
            }, "Button", "door", report);
            Wire(plates, bridges, (plate, targets) =>
            {
                plate.SetControlledBridges(targets);
                if (feedback != null) { feedback.Bind(plate, targets); plate.SetCircuitFeedback(feedback); }
            }, "Pressure plate", "bridge", report);
        }

        private static void Add<T>(Dictionary<string, List<T>> groups, string id, T tile)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            if (!groups.TryGetValue(id, out List<T> list)) groups.Add(id, list = new List<T>());
            list.Add(tile);
        }

        private static void Wire<TSource, TTarget>(Dictionary<string, List<TSource>> sources,
            Dictionary<string, List<TTarget>> targets, Action<TSource, TTarget[]> bind,
            string sourceName, string targetName, Action<string> report)
        {
            foreach (var group in sources)
            {
                if (!targets.TryGetValue(group.Key, out List<TTarget> matches))
                {
                    report?.Invoke($"{sourceName} link '{group.Key}' has no matching {targetName}.");
                    continue;
                }
                TTarget[] linked = matches.ToArray();
                foreach (TSource source in group.Value) bind(source, linked);
            }
        }
    }
}
