using System.Security.Cryptography;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;

namespace Devilution.Server.Host;

public sealed partial class AuthoritativeTcpServer
{
    private sealed record VerifiedHeroPeer(string GroupId, string OwnerKeyId);
    private readonly object heroKeyGate = new();
    private byte[]? localHeroKey;

    private byte[] GetMultiplayerHeroKey()
    {
        if (MultiplayerHeroSigningKey is { Length: MultiplayerHeroHandoff.KeyBytes } shared) return shared;
        lock (heroKeyGate)
            return localHeroKey ??= ReadOrCreateHeroKey(MultiplayerMenuHeroesDirectory ?? CohortStore!.RootDirectory);
    }

    /** Unconfigured hosts have their own persistent key. Local games in one roster share their directory key. */
    private static byte[] ReadOrCreateHeroKey(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, ".multiplayer-hero-key");
        if (!File.Exists(path)) {
            var stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                if (!OperatingSystem.IsWindows())
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var file = new FileStream(stage, options)) {
                    file.Write(RandomNumberGenerator.GetBytes(MultiplayerHeroHandoff.KeyBytes));
                    file.Flush(flushToDisk: true);
                }
                try { File.Move(stage, path); }
                catch (IOException) when (File.Exists(path)) { }
            } finally {
                File.Delete(stage);
            }
        }
        using var current = File.OpenRead(path);
        if (current.Length != MultiplayerHeroHandoff.KeyBytes)
            throw new InvalidDataException("The saved multiplayer host key is invalid.");
        var key = new byte[MultiplayerHeroHandoff.KeyBytes];
        current.ReadExactly(key);
        return key;
    }

    private async Task<Envelope?> ReadAfterHeroProbeAsync(Stream stream,
        MultiplayerHeroChannel channel, MultiplayerHeroOffer offer, CancellationToken token)
    {
        await EnvelopeCodec.WriteAsync(stream, new Envelope { MultiplayerHeroOffer = offer }, token);
        var response = await EnvelopeCodec.ReadAsync(stream, token);
        return response is not null
            ? new Envelope { ClientHello = channel.ReadClientHello(response) } : response;
    }

    private Envelope ProjectHeroHello(Stream stream, ServerHello hello, MultiplayerHeroChannel? channel)
    {
        var envelope = new Envelope { ServerHello = hello };
        if (channel is null) return envelope;

        var projected = ProjectSnapshotGeometry(stream, envelope);
        return channel.ProtectServerHello(projected.ServerHello);
    }
}
