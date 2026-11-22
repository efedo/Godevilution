using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class AuthoritativeObjectSelectorTests
{
    [Fact]
    public void IgnoresPresentationOnlyObjects()
    {
        var snapshot = SnapshotWithObject(new ObjectSnapshot {
            EntityId = 21,
            ObjectId = 4,
        });

        Assert.Null(AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4));
    }

    [Fact]
    public void SelectFirstIgnoresPresentationOnlyAndOffLevelObjects()
    {
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 9 } },
            Objects = {
                new ObjectSnapshot { EntityId = 10, LevelId = 9, EffectKind = 1 },
                new ObjectSnapshot { EntityId = 11, LevelId = 9, EffectKind = 0 },
                new ObjectSnapshot { EntityId = 12, LevelId = 8, EffectKind = 1 },
                new ObjectSnapshot { EntityId = 13, LevelId = 9, EffectKind = 1, Activated = true },
                new ObjectSnapshot { EntityId = 14, LevelId = 9, EffectKind = 1 },
            },
        };

        Assert.Equal(10U, AuthoritativeObjectSelector.SelectFirst(snapshot)?.EntityId);
    }

    [Theory]
    [InlineData(1, 0, 0, 0, 0, false)]
    [InlineData(0, 7u, 0, 0, 0, false)]
    [InlineData(0, 0, 2, 0, 0, false)]
    [InlineData(0, 0, 0, 1, 0, false)]
    [InlineData(0, 0, 0, 0, 1, false)]
    [InlineData(0, 0, 0, 0, 0, true)]
    public void SelectsEveryAuthoredInteractionKind(
        int effectKind,
        uint questId,
        int transitionKind,
        int rewardKind,
        int followUpKind,
        bool trapArmed)
    {
        var snapshot = SnapshotWithObject(new ObjectSnapshot {
            EntityId = 21,
            EffectKind = effectKind,
            QuestId = questId,
            QuestTransitionKind = transitionKind,
            RewardKind = rewardKind,
            QuestSequenceFollowUpKind = followUpKind,
            TrapArmed = trapArmed,
        });

        Assert.Equal(21U, AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4)?.EntityId);
    }

    [Fact]
    public void SelectsDialogueOnlyObjects()
    {
        var snapshot = SnapshotWithObject(new ObjectSnapshot {
            EntityId = 21,
            DialogueMessageId = 412,
        });

        Assert.Equal(21U, AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4)?.EntityId);
    }

    [Theory]
    [InlineData(42U, true)]
    [InlineData(43U, true)]
    [InlineData(41U, false)]
    [InlineData(44U, false)]
    public void SelectsNativeCatacombsDoorsOpenOrClosed(uint nativeObjectId, bool selectable)
    {
        var door = new ObjectSnapshot { EntityId = 21, NativeObjectId = nativeObjectId };
        var snapshot = SnapshotWithObject(door);

        Assert.Equal(selectable ? 21U : null, AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4)?.EntityId);
        door.MissilePassable = true;
        Assert.Equal(selectable ? 21U : null, AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4)?.EntityId);
        door.Destroyed = true;
        Assert.Null(AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4));
    }

    [Theory]
    [InlineData(1U, false, true)]
    [InlineData(1U, true, true)]
    [InlineData(28U, false, true)]
    [InlineData(28U, true, false)]
    [InlineData(8U, false, false)]
    public void SelectsOnlyDeclaredSetLevelInteractions(uint nativeType, bool operated, bool selectable)
    {
        const uint tomb = 0x8000_0003;
        var target = new ObjectSnapshot {
            EntityId = 21, LevelId = tomb, NativeObjectId = nativeType, Activated = operated,
            PositionX = 40, PositionY = 42, NativeSetLevelInteractable = true, KeepVisibleAfterActivation = true,
        };
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = tomb, PositionX = 40, PositionY = 41 } },
            Objects = { target },
        };
        Assert.Equal(selectable ? 21U : null, AuthoritativeObjectSelector.SelectAt(snapshot, 40, 42)?.EntityId);
        target.NativeSetLevelInteractable = false;
        Assert.Null(AuthoritativeObjectSelector.SelectAt(snapshot, 40, 42));
    }

    [Fact]
    public void SelectsNativeChestOnlyWhenServerCapabilityIsPresent()
    {
        var chest = new ObjectSnapshot {
            EntityId = 21,
            ObjectId = 5,
            LevelId = 42,
            PositionX = 3,
            PositionY = 4,
            NativeObjectId = 5,
            NativeChestInteractable = true,
            QuestTransitionRequiredVariable1 = -1,
            QuestTransitionRequiredVariable2 = -1,
        };
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 42 } },
            Objects = { chest },
        };

        Assert.Equal(21U, AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4)?.EntityId);

        chest.NativeChestInteractable = false;
        Assert.Null(AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4));
    }

    [Fact]
    public void DoesNotSelectMalformedNativeChestCapability()
    {
        var snapshot = SnapshotWithObject(new ObjectSnapshot {
            EntityId = 21,
            ObjectId = 5,
            NativeObjectId = 5,
            NativeChestInteractable = true,
            TrapArmed = true,
        });

        Assert.Null(AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4));
    }

    [Fact]
    public void RejectsInactiveOrMisplacedObjects()
    {
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 9 } },
            Objects = {
                new ObjectSnapshot {
                    EntityId = 11,
                    LevelId = 9,
                    PositionX = 3,
                    PositionY = 4,
                    EffectKind = 1,
                    Activated = true,
                },
                new ObjectSnapshot {
                    EntityId = 12,
                    LevelId = 8,
                    PositionX = 3,
                    PositionY = 4,
                    EffectKind = 1,
                },
                new ObjectSnapshot {
                    EntityId = 13,
                    LevelId = 9,
                    PositionX = 5,
                    PositionY = 4,
                    EffectKind = 1,
                },
            },
        };

        Assert.Null(AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4));
    }

    [Fact]
    public void TreatsZeroLevelAsVisibleCompatibilityWildcard()
    {
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 9 } },
            Objects = {
                new ObjectSnapshot {
                    EntityId = 21,
                    LevelId = 0,
                    PositionX = 3,
                    PositionY = 4,
                    EffectKind = 1,
                },
            },
        };

        Assert.Equal(21U, AuthoritativeObjectSelector.SelectAt(snapshot, 3, 4)?.EntityId);
    }

    [Fact]
    public void DoesNotSelectAnObjectOutsideProjectedNativeVision()
    {
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 9 } },
            Objects = {
                new ObjectSnapshot {
                    EntityId = 21,
                    LevelId = 9,
                    PositionX = 4,
                    EffectKind = 1,
                },
            },
            LevelGeometry = {
                new LevelGeometrySnapshot { LevelId = 9, Width = 5, Height = 1 },
            },
        };
        snapshot.LevelGeometry[0].NativeVisionBlockedCells.Add(1);

        Assert.Null(AuthoritativeObjectSelector.SelectAt(snapshot, 4, 0));
    }

    private static Snapshot SnapshotWithObject(ObjectSnapshot @object)
    {
        @object.LevelId = 9;
        @object.PositionX = 3;
        @object.PositionY = 4;
        return new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 9 } },
            Objects = { @object },
        };
    }
}
