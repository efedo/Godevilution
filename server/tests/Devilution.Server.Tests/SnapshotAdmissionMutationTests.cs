using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Xunit;
using static Devilution.Protocol.AuthoritativeProtocolLimits;

namespace Devilution.Server.Tests;

public sealed class SnapshotAdmissionMutationTests
{
    [Fact]
    public void ChecksNativeMonsterAiAndOwnership()
    {
        var corpus = new AdmissionCorpus();
        corpus.Reject(Layers.Both, CreateMonsterState, FirstMonster, [
            ("BatMovementModeAboveMaximum", monster => monster.BatMovementMode = MaximumNativeMonsterMovementMode + 1),
            ("RangedAvoidanceTurnAboveMaximum", monster => monster.RangedAvoidanceTurn = MaximumNativeMonsterMovementTurn + 1),
            ("RangedAvoidanceMovementModeBelowMinimum", monster => monster.RangedAvoidanceMovementMode = MinimumNativeMonsterMovementMode - 1),
            ("RhinoMovementTurnBelowMinimum", monster => monster.RhinoMovementTurn = MinimumNativeMonsterMovementTurn - 1),
            ("AvoidanceMovementTurnAboveMaximum", monster => monster.AvoidanceMovementTurn = MaximumNativeMonsterMovementTurn + 1),
            ("AvoidanceMovementModeAboveMaximum", monster => monster.AvoidanceMovementMode = MaximumNativeMonsterMovementMode + 1),
            ("SkeletonRangedMovementModeBelowMinimum", monster => monster.SkeletonRangedMovementMode = MinimumNativeMonsterMovementMode - 1),
            ("FatMovementModeAboveMaximum", monster => monster.FatMovementMode = MaximumNativeMonsterMovementMode + 1),
            ("RhinoMovementModeBelowMinimum", monster => monster.RhinoMovementMode = MinimumNativeMonsterMovementMode - 1),
            ("FallenFearTicksAboveMaximum", monster => monster.FallenFearTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("SneakRetreatTicksAboveMaximum", monster => monster.SneakRetreatTicks = MaximumNativeMonsterShortTimerTicks + 1),
            ("ScavengerHealingTicksAboveMaximum", monster => monster.ScavengerHealingTicks = MaximumNativeMonsterShortTimerTicks + 1),
            ("BatRetreatTicksAboveMaximum", monster => monster.BatRetreatTicks = MaximumNativeMonsterRetreatTicks + 1),
            ("BatMovementIdleTicksAboveMaximum", monster => monster.BatMovementIdleTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("RangedAvoidanceMoveTicksAboveMaximum", monster => monster.RangedAvoidanceMoveTicks = MaximumNativeMonsterMovementTicks + 1),
            ("RangedAvoidanceMovementIdleTicksBelowMinimum", monster => monster.RangedAvoidanceMovementIdleTicks = -2),
            ("RhinoMovementTicksAboveMaximum", monster => monster.RhinoMovementTicks = MaximumNativeMonsterMovementTicks + 1),
            ("AvoidanceMovementTicksBelowMinimum", monster => monster.AvoidanceMovementTicks = -2),
            ("AvoidanceMovementIdleTicksAboveMaximum", monster => monster.AvoidanceMovementIdleTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("SkeletonMeleeDelayTicksAboveMaximum", monster => monster.SkeletonMeleeDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("SkeletonRangedMovementIdleTicksBelowMinimum", monster => monster.SkeletonRangedMovementIdleTicks = -2),
            ("FatMovementIdleTicksAboveMaximum", monster => monster.FatMovementIdleTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("RhinoMovementIdleTicksBelowMinimum", monster => monster.RhinoMovementIdleTicks = -2),
            ("RhinoDelayTicksAboveMaximum", monster => monster.RhinoDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("SkeletonKingDelayTicksAboveMaximum", monster => monster.SkeletonKingDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("HorkDemonDelayTicksAboveMaximum", monster => monster.HorkDemonDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("HorkDemonMoveTicksBelowMinimum", monster => monster.HorkDemonMoveTicks = -2),
            ("HorkDemonMoveTicksAboveMaximum", monster => monster.HorkDemonMoveTicks = MaximumNativeMonsterMovementTicks + 1),
            ("HorkDemonMoveTurnBelowMinimum", monster => monster.HorkDemonMoveTurn = -1),
            ("HorkDemonMoveTurnAboveMaximum", monster => monster.HorkDemonMoveTurn = 2),
            ("RangedAvoidanceDelayTicksAboveMaximum", monster => monster.RangedAvoidanceDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("SnakeDelayTicksAboveMaximum", monster => monster.SnakeDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("CounselorDelayTicksAboveMaximum", monster => monster.CounselorDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("AvoidanceDelayTicksAboveMaximum", monster => monster.AvoidanceDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("RangedDelayTicksAboveMaximum", monster => monster.RangedDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("MegaDelayTicksAboveMaximum", monster => monster.MegaDelayTicks = MaximumNativeMonsterAiTimerTicks + 1),
            ("CounselorRetreatTicksAboveMaximum", monster => monster.CounselorRetreatTicks = MaximumNativeMonsterRetreatTicks + 1),
            ("ItemSeedWithoutAiSeed", monster => monster.MonsterItemSeed = 1),
            ("AiSeedWithoutItemSeed", monster => monster.MonsterAiSeed = 1),
        ]);

        foreach (var (ticks, turn) in new[] {
            (-1, 0),
            (0, 1),
            (MaximumNativeMonsterMovementTicks, 1),
        }) {
            corpus.Accept($"HorkDemonMoveGoal({ticks}, {turn})", Layers.Both, layer => {
                var snapshot = CreateMonsterState(layer);
                var monster = FirstMonster(snapshot);
                monster.HorkDemonMoveTicks = ticks;
                monster.HorkDemonMoveTurn = turn;
                return snapshot;
            });
        }

        corpus.Reject(Layers.Both, CreateDungeonMonsterState, FirstMonster, [
            ("NativeAiIdentityTooLong", monster => monster.NativeAi = new string('x', MaximumIdentityBytes + 1)),
            ("NativeAiIdentityWithNul", monster => monster.NativeAi = "bad\0ai"),
            ("FallenFearDirectionAboveMaximum", monster => monster.FallenFearDirection = MaximumNativeMonsterDirection + 1),
            ("BatRetreatDirectionBelowMinimum", monster => monster.BatRetreatDirection = -1),
            ("ScavengerCorpseMissing", monster => monster.ScavengerCorpseEntityId = 2),
        ]);
        corpus.Reject(Layers.Both, CreateDungeonMonsterState, snapshot => snapshot, [
            ("ScavengerCorpseOnOtherLevel", snapshot => {
                snapshot.Corpses.Add(new CorpseSnapshot { EntityId = 2, LevelId = 2 });
                FirstMonster(snapshot).ScavengerCorpseEntityId = 2;
            }),
        ]);

        corpus.Accept("PlayerMinionWithLocalOwner", Layers.Both, CreatePlayerMinionState);
        corpus.Reject(Layers.Both, CreatePlayerMinionState, snapshot => snapshot, [
            ("PlayerMinionOwnerMissing", snapshot => FirstMonster(snapshot).OwnerPlayerId = 8),
            ("PlayerMinionOwnerOnOtherLevel", snapshot => snapshot.Players[0].LevelId = 2),
        ]);
        corpus.AssertPassed();
    }

    [Fact]
    public void ChecksMonsterVitalityAndCombat()
    {
        var corpus = new AdmissionCorpus();
        corpus.Reject(Layers.Host, CreateMonsterState, FirstMonster, [
            ("LegacyDeadMonsterWithPositiveHitPoints", monster => {
                monster.HitPoints = 1;
                monster.MaxHitPoints = 1;
                monster.Alive = false;
            }),
            ("LegacyUniqueIdentityWithoutUniqueFlag", monster => monster.UniqueIdentity = "unique-without-flag"),
            ("FireResistanceAboveMaximum", monster => monster.FireResistance = 101),
        ]);
        corpus.Reject(Layers.Client, _ => CreateLivingClientMonster(), FirstMonster, [
            ("HitPointsAboveMaximum", monster => monster.HitPoints = 6),
            ("HitPointsQ6AboveMaximum", monster => monster.HitPointsQ6 = 321),
            ("MaximumBelowHitPointsWithQ6", monster => monster.MaxHitPoints = 2),
            ("MaximumBelowHitPointsWithoutQ6", monster => {
                monster.HitPointsQ6 = 0;
                monster.MaxHitPointsQ6 = 0;
                monster.MaxHitPoints = 2;
            }),
            ("NegativeHitPoints", monster => monster.HitPoints = -1),
            ("DeadMonsterWithPositiveHitPointsQ6", monster => monster.Alive = false),
            ("AliveMonsterWithoutHitPoints", monster => {
                monster.Alive = true;
                monster.HitPoints = 0;
                monster.HitPointsQ6 = 0;
            }),
            ("UndefinedDialogueState", monster => monster.DialogueState = (MonsterDialogueState)3),
            ("NegativeAttackDamage", monster => monster.AttackDamage = -1),
            ("MinDamageAboveMaxDamage", monster => monster.MinDamage = 5),
            ("NegativeMaxDamage", monster => monster.MaxDamage = -1),
            ("MinSpecialDamageAboveMaxSpecialDamage", monster => monster.MinDamageSpecial = 5),
            ("NegativeMaxSpecialDamage", monster => monster.MaxDamageSpecial = -1),
            ("NegativeAggroRange", monster => monster.AggroRange = -1),
            ("NegativeMonsterLevel", monster => monster.MonsterLevel = -1),
            ("DeathAnimationTicksAboveMaximum", monster => monster.DeathAnimationTicks = 1025),
            ("NegativeDeathTicksRemaining", monster => monster.DeathTicksRemaining = -1),
            ("ExperienceRewardAboveMaximum", monster => monster.ExperienceReward = 1_000_001),
            ("AsciiUniqueIdentityTooLong", monster => monster.UniqueIdentity = new string('x', 129)),
            ("Utf8UniqueIdentityTooLong", monster => monster.UniqueIdentity = new string('\u00e9', 65)),
            ("UniqueIdentityWithoutUniqueFlag", monster => monster.UniqueIdentity = "not-unique"),
            ("ToHitAboveMaximum", monster => monster.ToHit = 256),
            ("NegativeSpecialToHit", monster => monster.ToHitSpecial = -1),
            ("IntelligenceAboveMaximum", monster => monster.Intelligence = 256),
            ("DirectionAboveMaximum", monster => monster.Direction = 8),
            ("FireResistanceBelowMinimum", monster => monster.FireResistance = -101),
            ("LightningResistanceAboveMaximum", monster => monster.LightningResistance = 101),
            ("MagicResistanceBelowMinimum", monster => monster.MagicResistance = -101),
            ("AcidResistanceAboveMaximum", monster => monster.AcidResistance = 101),
            ("OwnerOnNonMinion", monster => monster.OwnerPlayerId = 11),
            ("DeathTimelineOnLivingMonster", monster => {
                monster.DeathAnimationTicks = 5;
                monster.DeathTicksRemaining = 1;
            }),
        ]);
        corpus.AssertPassed();
    }

    [Fact]
    public void ChecksMonsterPackRelations()
    {
        var corpus = new AdmissionCorpus();
        corpus.Accept("LegacyPackWithLeader", Layers.Host, _ => new Snapshot {
            Monsters = {
                new MonsterSnapshot {
                    EntityId = 1,
                    LevelId = 1,
                    Alive = true,
                    HitPoints = 1,
                    MaxHitPoints = 1,
                },
                new MonsterSnapshot {
                    EntityId = 2,
                    LevelId = 1,
                    LeaderRelation = 1,
                    LeaderEntityId = 1,
                },
            },
        });
        corpus.Reject(Layers.Host, CreateMonsterState, FirstMonster, [
            ("LegacyPackWithUnknownLeader", monster => {
                monster.LeaderRelation = 1;
                monster.LeaderEntityId = 99;
            }),
        ]);
        corpus.Accept("ClientRetainsPackRelation", Layers.Client, _ => {
            var snapshot = CreateClientPack();
            snapshot.Monsters[0].PackSize = 2;
            snapshot.Monsters[0].ActiveForTicks = 6;
            snapshot.Monsters[1].PackSize = 2;
            snapshot.Monsters[1].ActiveForTicks = 5;
            return snapshot;
        }, assertClientState: admitted => {
            Assert.Equal(9U, admitted.Monsters[1].LeaderEntityId);
            Assert.Equal(1, admitted.Monsters[1].LeaderRelation);
            Assert.Equal(2, admitted.Monsters[0].PackSize);
            Assert.Equal(5, admitted.Monsters[1].ActiveForTicks);
        });
        corpus.Reject(Layers.Client, _ => CreateClientPack(), snapshot => snapshot.Monsters[1], [
            ("PackFollowerWithoutLeader", monster => monster.LeaderEntityId = 0),
            ("PackFollowerWithUnknownLeader", monster => monster.LeaderEntityId = 11),
            ("UndefinedPackRelation", monster => monster.LeaderRelation = 3),
            ("UniquePackFollower", monster => monster.IsUnique = true),
            ("PackSizeAboveMaximum", monster => monster.PackSize = 256),
            ("NegativePackActiveTicks", monster => monster.ActiveForTicks = -1),
        ]);
        corpus.Reject(Layers.Client, _ => CreateClientPack(), FirstMonster, [
            ("PackLeaderMarkedDead", monster => monster.Alive = false),
        ]);
        corpus.AssertPassed();
    }


    [Fact]
    public void ChecksMonsterMovementAndOccupancy()
    {
        var corpus = new AdmissionCorpus();
        corpus.Accept("TimedAdjacentMonsterStep", Layers.Host, layer => {
            var snapshot = CreateMovingMonsterState(layer);
            var monster = FirstMonster(snapshot);
            monster.MovementStartedTick = 12;
            monster.MovementEffectTick = 13;
            return snapshot;
        });
        corpus.Accept("LegacyStationaryMonsterWithOmittedFutureTile", Layers.Client, _ => {
            var snapshot = CreateMonsterState(Layers.Client);
            var monster = FirstMonster(snapshot);
            monster.PositionX = 4;
            monster.PositionY = 5;
            monster.HitPoints = 10;
            monster.MaxHitPoints = 10;
            monster.Alive = true;
            return snapshot;
        }, precedingClientSnapshot: () => CreateMovingMonsterState(Layers.Client));
        corpus.Reject(Layers.Host, CreateMonsterState, FirstMonster, [
            ("LegacyMovingMonsterWithDistantDestination", monster => {
                monster.Moving = true;
                monster.PositionX = 1;
                monster.PositionY = 1;
                monster.FuturePositionX = 3;
                monster.FuturePositionY = 1;
            }),
            ("LegacyStationaryMonsterWithDistinctDestination", monster => {
                monster.PositionX = 1;
                monster.PositionY = 1;
                monster.FuturePositionX = 2;
                monster.FuturePositionY = 1;
            }),
            ("FallenStandAnimationFrameAboveMaximum", monster => monster.FallenStandAnimationFrame = 128),
            ("FallenStandAnimationTickAboveMaximum", monster => monster.FallenStandAnimationTick = 128),
            ("FallenRallyTicksAboveMaximum", monster => monster.FallenRallyTicks = 4097),
            ("LegacyMovingMonsterWithMissingDestinationAndInvertedTiming", monster => {
                monster.Moving = true;
                monster.MovementStartedTick = 12;
                monster.MovementEffectTick = 11;
            }),
            ("StationaryMonsterWithEffectTick", monster => monster.MovementEffectTick = 13),
        ]);
        corpus.Reject(Layers.Client, CreateMovingMonsterState, FirstMonster, [
            ("MovingMonsterWithDistantDestination", monster => monster.FuturePositionX = 5),
            ("MovingMonsterWithInvertedTiming", monster => {
                monster.MovementStartedTick = 12;
                monster.MovementEffectTick = 11;
            }),
            ("StationaryMonsterWithDistinctDestination", monster => monster.Moving = false),
        ]);
        var overflowingDelta = CreateMonsterState(Layers.Client);
        FirstMonster(overflowingDelta).Moving = true;
        FirstMonster(overflowingDelta).FuturePositionX = int.MinValue;
        corpus.RejectFirstClientSnapshot("MonsterMoveWithOverflowingDelta", overflowingDelta);
        corpus.AssertPassed();
    }

    // Client controls include a local player. Preserve the host's player-free
    // legacy payloads and the client's admitted control for each mutation.
    private static Snapshot CreateMonsterState(Layers layer)
        => layer == Layers.Host
            ? new Snapshot { Monsters = { new MonsterSnapshot { EntityId = 1 } } }
            : new Snapshot {
                Players = { new PlayerSnapshot { EntityId = 7 } },
                Monsters = { new MonsterSnapshot { EntityId = 9 } },
            };

    private static Snapshot CreateDungeonMonsterState(Layers layer)
    {
        var snapshot = CreateMonsterState(layer);
        FirstMonster(snapshot).LevelId = 1;
        if (layer == Layers.Client)
            snapshot.Players[0].LevelId = 1;
        return snapshot;
    }

    private static Snapshot CreatePlayerMinionState(Layers layer)
    {
        var snapshot = CreateDungeonMonsterState(layer);
        if (layer == Layers.Host)
            snapshot.Players.Add(new PlayerSnapshot { EntityId = 7, LevelId = 1 });
        var minion = FirstMonster(snapshot);
        minion.IsPlayerMinion = true;
        minion.OwnerPlayerId = 7;
        return snapshot;
    }

    private static Snapshot CreateLivingClientMonster()
    {
        var snapshot = CreateMonsterState(Layers.Client);
        var monster = FirstMonster(snapshot);
        monster.Alive = true;
        monster.HitPoints = 3;
        monster.MaxHitPoints = 5;
        monster.HitPointsQ6 = 192;
        monster.MaxHitPointsQ6 = 320;
        return snapshot;
    }

    private static Snapshot CreateClientPack()
        => new() {
            Players = { new PlayerSnapshot { EntityId = 7 } },
            Monsters = {
                new MonsterSnapshot {
                    EntityId = 9,
                    Alive = true,
                    HitPoints = 5,
                    MaxHitPoints = 5,
                },
                new MonsterSnapshot {
                    EntityId = 10,
                    Alive = true,
                    HitPoints = 5,
                    MaxHitPoints = 5,
                    LeaderEntityId = 9,
                    LeaderRelation = 1,
                },
            },
        };

    private static Snapshot CreateMovingMonsterState(Layers layer)
    {
        var snapshot = CreateMonsterState(layer);
        var monster = FirstMonster(snapshot);
        monster.Moving = true;
        monster.PositionX = layer == Layers.Host ? 1 : 2;
        monster.PositionY = layer == Layers.Host ? 1 : 3;
        monster.FuturePositionX = monster.PositionX + 1;
        monster.FuturePositionY = monster.PositionY;
        return snapshot;
    }

    private static MonsterSnapshot FirstMonster(Snapshot snapshot) => snapshot.Monsters[0];

    [Flags]
    private enum Layers
    {
        Host = 1,
        Client = 2,
        Both = Host | Client,
    }

    private sealed class AdmissionCorpus
    {
        private readonly HashSet<string> caseIds = new(StringComparer.Ordinal);
        private readonly List<Exception> failures = [];

        public void Reject<T>(
            Layers layers, Func<Layers, Snapshot> createControl, Func<Snapshot, T> selectTarget,
            (string Id, Action<T> Mutate)[] cases)
        {
            foreach (var (id, mutate) in cases) {
                Check(id, layers, layer => {
                    var control = createControl(layer);
                    var invalid = control.Clone();
                    mutate(selectTarget(invalid));
                    if (layer == Layers.Host) {
                        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(invalid));
                    } else {
                        var model = new AuthoritativeClientModel();
                        ApplyToClient(model, control);
                        Assert.Throws<InvalidDataException>(() => ApplyToClient(model, invalid));
                    }
                });
            }
        }

        public void RejectFirstClientSnapshot(string id, Snapshot invalid)
            => Check(id, Layers.Client, _ => {
                var model = new AuthoritativeClientModel();
                Assert.Throws<InvalidDataException>(() => ApplyToClient(model, invalid));
            });

        public void Accept(
            string id, Layers layers, Func<Layers, Snapshot> createSnapshot,
            Action<Snapshot>? assertClientState = null, Func<Snapshot>? precedingClientSnapshot = null)
        {
            Check(id, layers, layer => {
                var snapshot = createSnapshot(layer);
                if (layer == Layers.Host) {
                    AuthoritativeSnapshotValidator.Validate(snapshot);
                } else {
                    var model = new AuthoritativeClientModel();
                    if (precedingClientSnapshot is not null)
                        ApplyToClient(model, precedingClientSnapshot());
                    ApplyToClient(model, snapshot);
                    assertClientState?.Invoke(model.Snapshot!);
                }
            });
        }

        public void AssertPassed()
        {
            Assert.NotEmpty(caseIds);
            if (failures.Count != 0)
                throw new AggregateException("Snapshot admission cases failed.", failures);
        }

        private void Check(string id, Layers layers, Action<Layers> check)
        {
            Assert.True(caseIds.Add(id), $"Duplicate snapshot admission case {id}.");
            if ((layers & Layers.Host) != 0)
                CheckLayer(id, Layers.Host, check);
            if ((layers & Layers.Client) != 0)
                CheckLayer(id, Layers.Client, check);
        }

        private void CheckLayer(string id, Layers layer, Action<Layers> check)
        {
            try {
                check(layer);
            } catch (Exception error) when (error is not (OperationCanceledException or OutOfMemoryException)) {
                failures.Add(new InvalidOperationException($"Snapshot admission case {id} ({layer}).", error));
            }
        }

        private static void ApplyToClient(AuthoritativeClientModel model, Snapshot snapshot)
            => model.Apply(new AuthoritativeClientMessage(Snapshot: snapshot));
    }
}

