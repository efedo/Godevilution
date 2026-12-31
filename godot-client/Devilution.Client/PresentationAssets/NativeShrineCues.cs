using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/**
 * OperateShrine's InitDiabloMsg from the host's dialogue event, whose source is the player who used the shrine and
 * whose target is the shrine (also a goat shrine or cauldron). Native raises each message only for MyPlayer, except
 * the second Spooky and Tainted messages, which every other player on the level sees.
 */
internal static class NativeShrineCues
{
    /** MsgStrings EMSG_SHRINE_MYSTERIOUS to EMSG_SHRINE_TAINTED2. */
    private const int FirstMessage = 12, Spooky2 = 31, LastMessage = 39;

    internal static bool IsCue(DialogueEvent dialogue, Snapshot? snapshot)
        => dialogue.QuestId == 0 && dialogue.MessageId is >= FirstMessage and <= LastMessage && dialogue.Text.Length != 0
            && snapshot?.Objects.Any(row => row.EntityId == dialogue.TargetEntityId
                && row.NativeObjectId is 59 or 60 or 79 or 80) == true;

    /** The text for this client's player, or null when native shows it nothing. */
    internal static string? Message(DialogueEvent dialogue, uint localEntityId)
    {
        var forOthers = dialogue.MessageId is Spooky2 or LastMessage;
        return dialogue.SourceEntityId == localEntityId != forOthers ? dialogue.Text : null;
    }
}
