using UnityEngine;

public enum AfterDialogueLine { None, PigeonDelivery, RevealLetterBack, UnlockForest, BirdDeparture, ScheduleGoat }

[System.Serializable]
public class DialogueLine
{
    [TextArea(1, 4)] public string text;
    [Tooltip("Check for the player's bubble. Leave unchecked for the customer's bubble.")]
    public bool playerSpeaks;
    [Tooltip("Runs when the player advances past this line.")]
    public AfterDialogueLine afterLine;
}

[System.Serializable]
public class KeyNpc
{
    public string displayName;
    [Min(1)] public int npcId = 1;
    public Sprite sprite;
}

public class NpcReferenceAttribute : PropertyAttribute
{
    public readonly bool includeRandom;
    public NpcReferenceAttribute(bool includeRandom) => this.includeRandom = includeRandom;
}

[System.Serializable]
public class KeyVisit
{
    [Min(1)] public int visitNumber = 1;
    [NpcReference(false)] public int npcId = 1;
}

[System.Serializable]
public class CustomerConversation
{
    [NpcReference(true)] public int npcId;
    public DialogueLine[] lines;
}

[System.Serializable]
public class BetweenCustomerDialogue
{
    [Tooltip("Play after this numbered customer leaves when After NPC ID is 0. 0 disables numbered playback.")]
    [Min(0)] public int afterCustomer = 1;
    [Tooltip("Optional key NPC ID. When positive, follow this character's visit instead of the numbered customer schedule.")]
    [Min(0)] public int afterNpcId;
    [Tooltip("Which visit by that NPC triggers these lines (1 = first visit). Used only when After NPC ID is positive.")]
    [Min(1)] public int afterNpcVisit = 1;
    public PersonalDialogueLine[] playerLines;

    public bool MatchesVisit(int customerNumber, int npcId, int npcVisit) => afterNpcId > 0
        ? npcId == afterNpcId && afterNpcVisit > 0 && npcVisit == afterNpcVisit
        : afterCustomer > 0 && customerNumber == afterCustomer;
}

[System.Serializable]
public class PersonalDialogueLine
{
    [TextArea(1, 4)] public string text;
    public AfterDialogueLine afterLine;
}
