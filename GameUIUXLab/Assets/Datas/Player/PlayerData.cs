using UnityEngine;

[CreateAssetMenu(fileName = "NewPlayerData", menuName = "Scriptable Objects/Player Data")]
public class PlayerData : ScriptableObject
{
    public string CharacterName;
    public Sprite Portrait;
    [TextArea(2, 4)] public string Description;
    public int MaxHp;
    public StarterDeckData StarterDeck;
    public RelicData StartingRelic;
}
