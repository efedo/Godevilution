using System.Runtime.CompilerServices;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Server.Host;

public sealed partial class AuthoritativeTcpServer
{
    // The existing connection writer owns each cache. Weak keys release large baselines after disconnect.
    private readonly ConditionalWeakTable<Stream, AuthoritativeSnapshotGeometryCache> snapshotGeometryCaches = new();
    private readonly ConditionalWeakTable<Stream, object> legacySnapshotNames = new();
    private static readonly object LegacySnapshotNameMarker = new();

    private Envelope ProjectSnapshotGeometry(Stream stream, Envelope envelope)
    {
        if (envelope.Snapshot is { } body && legacySnapshotNames.TryGetValue(stream, out _)
            && body.Players.Any(player => !AuthoritativePlayerNameRules.IsLegacyWireName(player.CharacterName))) {
            // Scope the fallback to this writer. Other viewers and the canonical hash keep the real name.
            envelope.Snapshot = body.Clone();
            foreach (var player in envelope.Snapshot.Players)
                if (!AuthoritativePlayerNameRules.IsLegacyWireName(player.CharacterName))
                    player.CharacterName = "";
        }
        if (!snapshotGeometryCaches.TryGetValue(stream, out var cache)) return envelope;
        if (envelope.ServerHello is { } hello) {
            hello.SupportsSnapshotReferences = cache.UseSnapshotReferences;
            hello.SupportsLevelScopedIdleReferences = cache.LevelScopedIdleReferences;
            hello.SupportsLevelScopedSnapshots = cache.LevelScopedSnapshots;
        }
        if (envelope.Snapshot is { } snapshot) {
            // The writer owns the envelope; preserve its unknown fields and the actual wire-size counters.
            envelope.Snapshot = cache.Project(snapshot);
            if (envelope.CalculateSize() > AuthoritativeProtocolLimits.MaximumEnvelopeBytes) {
                // Revision metadata must not reject a formerly valid maximum-size envelope.
                envelope.Snapshot = cache.ProjectComplete(snapshot);
                if (cache.LevelScopedSnapshots) cache.DisableReferences();
                else snapshotGeometryCaches.Remove(stream);
            }
        }
        return envelope;
    }
}
