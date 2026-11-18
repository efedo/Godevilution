using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeShopReceiptBoundaryTests
{
    [Theory]
    [InlineData(false, 1UL)] [InlineData(false, 2UL)]
    [InlineData(true, 1UL)] [InlineData(true, 2UL)]
    public void AdriaOpenAndCloseWaitForTheSuccessfulRescheduledReceiptAndItsSnapshot(bool close, ulong late)
    {
        var command = close ? new Command { CloseStoreRequested = new() } : new Command { OpenStoreRequested = new() { StoreId = 2 } };
        var model = Admit(command.IntentCase, 100 + late);
        var state = Boundary(model);
        Assert.True(model.LastCommandWasApplied);
        Assert.False(AcceptanceCommandBoundary.CommandApplied(state, 5, 5, model.LastCommandWasApplied, "Adria shop"));
        state.Snapshot!.Tick = 100 + late;
        Assert.False(AcceptanceCommandBoundary.CommandApplied(state with { PendingCount = 1 }, 5, 5, model.LastCommandWasApplied, "Adria shop"));
        Assert.True(AcceptanceCommandBoundary.CommandApplied(state, 5, 5, model.LastCommandWasApplied, "Adria shop"));
    }

    [Theory]
    [InlineData(Command.IntentOneofCase.MoveRequested)] [InlineData(Command.IntentOneofCase.CastRequested)]
    [InlineData(Command.IntentOneofCase.PurchaseRequested)]
    public void GameplayCannotBorrowTheShopRescheduleException(Command.IntentOneofCase intent)
    {
        var model = Admit(intent, 101);
        Assert.False(model.LastCommandWasApplied);
        var error = Assert.Throws<InvalidOperationException>(() => AcceptanceCommandBoundary.CommandApplied(
            Boundary(model), 5, 5, model.LastCommandWasApplied, "Gameplay"));
        Assert.Contains("Rescheduled", error.Message);
    }

    [Theory]
    [InlineData(100UL)] [InlineData(103UL)]
    public void ShopReschedulesOutsideTheNativeHostToleranceStillFail(ulong appliedTick)
    {
        var model = Admit(Command.IntentOneofCase.OpenStoreRequested, appliedTick);
        Assert.False(model.LastCommandWasApplied);
        Assert.Throws<InvalidOperationException>(() => AcceptanceCommandBoundary.CommandApplied(
            Boundary(model), 5, 5, model.LastCommandWasApplied, "Adria shop"));
    }

    [Fact]
    public void RescheduledShopReceiptStillNeedsItsTransportCommandEvidence()
    {
        var model = Admit(Command.IntentOneofCase.CloseStoreRequested, 101, attachContext: false);
        Assert.False(model.LastCommandWasApplied);
        Assert.Throws<InvalidOperationException>(() => AcceptanceCommandBoundary.CommandApplied(
            Boundary(model), 5, 5, model.LastCommandWasApplied, "Close Adria"));
    }

    [Fact]
    public void ACorrelatedShopRetryCanRescheduleWithoutLosingItsOriginalIntent()
    {
        var model = Admit(Command.IntentOneofCase.OpenStoreRequested, 102, sequence: 6, intentSequence: 5);
        var state = Boundary(model) with { LastQueuedSequence = 6 };
        state.Snapshot!.Tick = 102;
        Assert.True(AcceptanceCommandBoundary.CommandApplied(state, 5, 5, model.LastCommandWasApplied, "Retry Adria"));
        Assert.Throws<InvalidOperationException>(() => AcceptanceCommandBoundary.CommandApplied(state, 6, 5,
            model.LastCommandWasApplied, "Unrelated command after Adria"));
    }

    [Fact]
    public void AcceptedQuickUseStillCompletesDuringACastWithoutWaitingForStand()
    {
        var model = Admit(Command.IntentOneofCase.UseConsumableRequested, 100, status: CommandStatus.Accepted);
        var state = Boundary(model);
        state.Player!.CombatMode = PlayerCombatMode.Spell; state.Player.CurrentAction = new() { Kind = PlayerActionKind.Cast };
        Assert.True(AcceptanceCommandBoundary.CommandApplied(state, 5, 5, model.LastCommandWasApplied, "Heal while casting"));
    }

    private static AcceptanceCommandBoundary.Observation Boundary(AuthoritativeClientModel model)
        => new(new Snapshot { Tick = 100, Players = { new PlayerSnapshot { EntityId = 1, Life = 9344, LifeMaximum = 9344 } } },
            model.LastCommandResult, 5, 0, model.LastCommandIntentSequence);

    private static AuthoritativeClientModel Admit(Command.IntentOneofCase intent, ulong tick,
        bool attachContext = true, ulong sequence = 5, ulong intentSequence = 5, CommandStatus status = CommandStatus.Rescheduled)
    {
        var acknowledgement = new CommandAck { Results = { new CommandResult {
            ClientSequence = sequence, ServerReceiptSequence = 10, AppliedTick = tick, Status = status,
        } } };
        var model = new AuthoritativeClientModel();
        model.Apply(new(Acknowledgement: CommandAck.Parser.ParseFrom(acknowledgement.ToByteArray())) {
            AcknowledgedCommands = attachContext ? [new(sequence, 100, intent) { IntentSequence = intentSequence }] : null,
        });
        return model;
    }
}
