using System;
using System.Collections.Generic;

using Platuva.Buildings;
using Platuva.Map;

namespace Platuva.Game
{
    // Shared gameplay events for tile placements, eruptions, hut destruction and building construction
    // Visual and camera effects synchronized among local and online players, and skipped during log replays 
    
    public static class GameEffectsEvents
    {
        public static event Action<TilePlacedEvent> TilePlaced;
        public static event Action<CatastropheEvent> CatastropheTriggered;
        public static event Action<HutsCrushedEvent> HutsCrushed;
        public static event Action<BuildingPlacedEvent> BuildingPlaced;
        public static event Action<BuildingRevealEvent> BuildingRevealed;
        
        public static void RaiseTilePlaced(TilePlacedEvent e) => TilePlaced?.Invoke(e);
        public static void RaiseCatastropheTriggered(CatastropheEvent e) => CatastropheTriggered?.Invoke(e);
        public static void RaiseHutsCrushed(HutsCrushedEvent e) => HutsCrushed?.Invoke(e);
        public static void RaiseBuildingPlaced(BuildingPlacedEvent e) => BuildingPlaced?.Invoke(e);
        public static void RaisedBuildingRevealed(BuildingRevealEvent e) => BuildingRevealed?.Invoke(e);
    }
    
    public readonly struct TilePlacedEvent
    {
        public readonly int Player;
        public readonly Hex Origin;
        public readonly int Rotation;
        public readonly Hex[] Cells;
        public readonly int Level;
        public readonly bool IsEruption;
        public readonly bool IsReplay;

        public TilePlacedEvent(int player, Hex origin, int rotation, Hex[] cells, int level, bool isEruption, bool isReplay)
        {
            Player = player;
            Origin = origin;
            Rotation = rotation;
            Cells = cells;
            Level = level;
            IsEruption = isEruption;
            IsReplay = isReplay;
        }
    }

    public readonly struct CatastropheEvent
    {
        public readonly int Player;
        public readonly Hex Origin;
        public readonly int Rotation;
        public readonly Hex[] Cells;
        public readonly int Level;
        public readonly bool IsReplay;

        public CatastropheEvent(int player, Hex origin, int rotation, Hex[] cells, int level, bool isReplay)
        {
            Player = player;
            Origin = origin;
            Rotation = rotation;
            Cells = cells;
            Level = level;
            IsReplay = isReplay;
        }
    }

    public readonly struct CrushedHutInfo
    {
        public readonly Hex Hex;
        public readonly Building Building;

        public CrushedHutInfo(Hex hex, Building building)
        {
            Hex = hex;
            Building = building;
        }
    }

    public readonly struct HutsCrushedEvent
    {
        public readonly int Player;
        public readonly IReadOnlyList<CrushedHutInfo> Huts;
        public readonly bool IsReplay;

        public HutsCrushedEvent(int player, IReadOnlyList<CrushedHutInfo> huts, bool isReplay)
        {
            Player = player;
            Huts = huts;
            IsReplay = isReplay;
        }
    }

    public readonly struct BuildingPlacedEvent
    {
        public readonly int Player;
        public readonly BuildingType Type;
        public readonly bool Expand;
        public readonly IReadOnlyList<Hex> Targets;
        public readonly bool IsReplay;

        public BuildingPlacedEvent(int player, BuildingType type, bool expand, IReadOnlyList<Hex> targets, bool isReplay)
        {
            Player = player;
            Type = type;
            Expand = expand;
            Targets = targets;
            IsReplay = isReplay;
        }
    }

    public readonly struct BuildingRevealEvent
    {
        public readonly Hex Hex;
        public readonly float PopDuration;

        public BuildingRevealEvent(Hex hex, float popDuration)
        {
            Hex = hex;
            PopDuration = popDuration;
        }
    }
}
