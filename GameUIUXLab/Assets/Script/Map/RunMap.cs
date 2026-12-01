using System;
using System.Collections.Generic;

public enum MapNodeType { Battle, Elite, Event, Rest, Treasure, Boss, Shop }

public sealed class MapNode
{
    private readonly List<int> outgoing = new List<int>();
    public int Id { get; }
    public int Row { get; }
    public int Column { get; }
    public MapNodeType Type { get; }
    public bool IsUnknown { get; }
    internal EncounterData InitialEncounter { get; }
    public EncounterData Encounter { get; internal set; }
    public MapEventData Event { get; }
    public ShopData Shop { get; }
    public bool Completed { get; internal set; }
    public IReadOnlyList<int> Outgoing { get; }
    public bool IsCombat => Type == MapNodeType.Battle || Type == MapNodeType.Elite || Type == MapNodeType.Boss;

    internal MapNode(int id, int row, int column, MapNodeType type, EncounterData encounter, MapEventData data,
        bool isUnknown = false, ShopData shop = null)
    {
        Id = id; Row = row; Column = column; Type = type; InitialEncounter = Encounter = encounter; Event = data;
        Shop = shop;
        IsUnknown = isUnknown;
        Outgoing = outgoing.AsReadOnly();
    }

    internal void Connect(int id) { if (!outgoing.Contains(id)) outgoing.Add(id); }

    public string Label
    {
        get
        {
            if (IsUnknown && !Completed) return "미지의 장소";
            switch (Type)
            {
                case MapNodeType.Elite: return "정예";
                case MapNodeType.Event: return "사건";
                case MapNodeType.Rest: return "휴식";
                case MapNodeType.Treasure: return "보물";
                case MapNodeType.Boss: return "보스";
                case MapNodeType.Shop: return "상점";
                default: return "전투";
            }
        }
    }
}

public sealed class RunMap
{
    private readonly List<MapNode> nodes;
    private const int IntroBattleCount = 2;
    private readonly RunMapData data;
    private int completedNormalBattles;
    private EncounterData lastElite;
    public int Seed { get; }
    public int Rows { get; }
    public IReadOnlyList<MapNode> Nodes { get; }
    public MapNode ActiveNode { get; private set; }
    public MapNode LastCompletedNode { get; private set; }
    public bool IsComplete => LastCompletedNode != null && LastCompletedNode.Type == MapNodeType.Boss;

    internal RunMap(List<MapNode> nodes, RunMapData data, int seed)
    {
        this.nodes = nodes;
        this.data = data;
        Nodes = nodes.AsReadOnly(); Rows = data.Rows; Seed = seed;
    }

    public MapNode Find(int id) => nodes.Find(n => n.Id == id);

    public bool CanEnter(int id) => CanEnterNode(Find(id));

    private bool CanEnterNode(MapNode node)
    {
        if (node == null || node.Completed || ActiveNode != null || IsComplete) return false;
        return LastCompletedNode == null ? node.Row == 0 : Contains(LastCompletedNode.Outgoing, node.Id);
    }

    public bool TryEnter(int id)
    {
        MapNode node = Find(id);
        if (!CanEnterNode(node)) return false;
        node.Encounter = SelectEncounter(node);
        ActiveNode = node;
        return true;
    }

    private EncounterData SelectEncounter(MapNode node)
    {
        var random = new Random(unchecked(Seed * 397 ^ node.Id));
        if (node.Type == MapNodeType.Battle && completedNormalBattles >= IntroBattleCount
            && data.HardBattles is { Length: > 0 } hard && random.Next(100) < data.HardBattlePercent)
            return hard[random.Next(hard.Length)];

        if (node.Type == MapNodeType.Elite && node.InitialEncounter == lastElite)
        {
            var alternatives = Array.FindAll(data.Elites, candidate => candidate != lastElite);
            if (alternatives.Length > 0) return alternatives[random.Next(alternatives.Length)];
        }

        return node.InitialEncounter;
    }

    public bool CompleteActiveNode()
    {
        if (ActiveNode == null) return false;
        if (ActiveNode.Type == MapNodeType.Battle) completedNormalBattles++;
        if (ActiveNode.Type == MapNodeType.Elite) lastElite = ActiveNode.Encounter;
        ActiveNode.Completed = true;
        LastCompletedNode = ActiveNode;
        ActiveNode = null;
        return true;
    }

    public void CancelActiveNode() => ActiveNode = null;

    private static bool Contains(IReadOnlyList<int> ids, int id)
    {
        foreach (int value in ids) if (value == id) return true;
        return false;
    }
}

